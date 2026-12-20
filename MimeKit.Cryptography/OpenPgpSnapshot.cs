//
// OpenPgpSnapshot.cs
//
// Author: Jeffrey Stedfast <jestedfa@microsoft.com>
//
// Copyright (c) 2013-2026 .NET Foundation and Contributors
//
// Permission is hereby granted, free of charge, to any person obtaining a copy
// of this software and associated documentation files (the "Software"), to deal
// in the Software without restriction, including without limitation the rights
// to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
// copies of the Software, and to permit persons to whom the Software is
// furnished to do so, subject to the following conditions:
//
// The above copyright notice and this permission notice shall be included in
// all copies or substantial portions of the Software.
//
// THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
// IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
// FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
// AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
// LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
// OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN
// THE SOFTWARE.
//

using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

using MimeKit.IO;
using MimeKit.Utils;

namespace MimeKit.Cryptography {
	sealed class OpenPgpSnapshot : IDisposable
	{
		readonly SemaphoreSlim mutex = new SemaphoreSlim (1, 1);
		readonly object lifetimeLock = new object ();
		readonly Func<Stream>? temporaryStreamFactory;
		readonly long threshold;
		Stream storage = new MemoryBlockStream ();
		int owners = 1;
		bool disposed;

		internal OpenPgpSnapshot (OpenPgpScanOptions options)
		{
			threshold = options.Storage == OpenPgpScanStorage.Buffered ? options.MemoryThreshold : long.MaxValue;
			temporaryStreamFactory = options.TemporaryStreamFactory;
		}

		internal bool IsFileBacked {
			get { return storage is FileStream; }
		}

#if !NET7_0_OR_GREATER
		[System.Runtime.InteropServices.DllImport ("libc", SetLastError = true)]
		static extern int mkdir (string path, uint mode);
#endif

		static FileStream CreateFile (FileOptions options)
		{
			var path = Path.Combine (Path.GetTempPath (), Path.GetRandomFileName ());
#if NET7_0_OR_GREATER
			var settings = new FileStreamOptions {
				Mode = FileMode.CreateNew, Access = FileAccess.ReadWrite, Share = FileShare.None, Options = options | FileOptions.DeleteOnClose
			};

			if (!OperatingSystem.IsWindows ())
				settings.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;

			return new FileStream (path, settings);
#else
			if (Path.DirectorySeparatorChar == '\\')
				return new FileStream (path, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None, 4096, options | FileOptions.DeleteOnClose);

			// Older runtimes cannot specify a Unix creation mode on FileStream. Unlink
			// the empty file inside a private directory before writing any content.
			if (mkdir (path, 0x1c0) != 0)
				throw new IOException ("Could not create a private snapshot directory.", System.Runtime.InteropServices.Marshal.GetLastWin32Error ());

			FileStream? file = null;

			try {
				var name = Path.Combine (path, "snapshot");

				try {
					file = new FileStream (name, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None, 4096, options);
					File.Delete (name);
				} finally {
					Directory.Delete (path);
				}

				return file;
			} catch {
				file?.Dispose ();
				throw;
			}
#endif
		}

		internal void Append (byte[] buffer, int count)
		{
			if (storage is MemoryBlockStream memory && count > threshold - memory.Length) {
				storage = temporaryStreamFactory?.Invoke () ?? CreateFile (FileOptions.None);

				using (memory) {
					memory.Position = 0;
					memory.CopyTo (storage);
				}
			}

			storage.Write (buffer, 0, count);
		}

		internal async Task AppendAsync (byte[] buffer, int count, CancellationToken cancellationToken)
		{
			if (storage is MemoryBlockStream memory && count > threshold - memory.Length) {
				storage = temporaryStreamFactory?.Invoke () ?? CreateFile (FileOptions.Asynchronous);

				using (memory) {
					memory.Position = 0;
					await memory.CopyToAsync (storage, 81920, cancellationToken).ConfigureAwait (false);
				}
			}

			await storage.WriteAsync (buffer, 0, count, cancellationToken).ConfigureAwait (false);
		}

		internal void Flush ()
		{
			storage.Flush ();
		}

		internal Task FlushAsync (CancellationToken cancellationToken)
		{
			return storage.FlushAsync (cancellationToken);
		}

		internal Stream OpenRead (long offset, long length)
		{
			lock (lifetimeLock) {
				if (disposed)
					throw new ObjectDisposedException (nameof (OpenPgpDocument));

				var view = new View (this, offset, length);
				owners++;

				return view;
			}
		}

		void Release ()
		{
			lock (lifetimeLock) {
				if (--owners == 0) {
					mutex.Dispose ();
					storage.Dispose ();
				}
			}
		}

		/// <summary>
		/// Release the document's reference to the snapshot.
		/// </summary>
		/// <remarks>
		/// The backing stream is closed when the last open view releases its reference.
		/// </remarks>
		public void Dispose ()
		{
			lock (lifetimeLock) {
				if (!disposed) {
					disposed = true;
					Release ();
				}
			}
		}

		sealed class View : Stream
		{
			readonly long start, length;
			OpenPgpSnapshot? snapshot;
			long position;

			internal View (OpenPgpSnapshot snapshot, long start, long length)
			{
				this.snapshot = snapshot;
				this.start = start;
				this.length = length;
			}

			OpenPgpSnapshot Snapshot {
				get { return snapshot ?? throw new ObjectDisposedException (nameof (View)); }
			}

			/// <summary>
			/// Get whether the view supports reading.
			/// </summary>
			/// <remarks>
			/// The view remains readable after the document is disposed.
			/// </remarks>
			/// <value><see langword="true"/> while the view is open; otherwise, <see langword="false"/>.</value>
			public override bool CanRead {
				get { return snapshot != null; }
			}

			/// <summary>
			/// Get whether the view supports seeking.
			/// </summary>
			/// <remarks>
			/// Seeking is restricted to the view's range within the snapshot.
			/// </remarks>
			/// <value><see langword="true"/> while the view is open; otherwise, <see langword="false"/>.</value>
			public override bool CanSeek {
				get { return snapshot != null; }
			}

			/// <summary>
			/// Get whether the view supports writing.
			/// </summary>
			/// <remarks>
			/// All views of the snapshot are read-only.
			/// </remarks>
			/// <value>Always <see langword="false"/>.</value>
			public override bool CanWrite {
				get { return false; }
			}

			/// <summary>
			/// Get the length of the view.
			/// </summary>
			/// <remarks>
			/// The length excludes bytes outside the requested range.
			/// </remarks>
			/// <value>The length of the view in bytes.</value>
			public override long Length {
				get {
					_ = Snapshot;
					return length;
				}
			}

			/// <summary>
			/// Get or set the current position in the view.
			/// </summary>
			/// <remarks>
			/// Changing the position does not affect other views of the same snapshot.
			/// </remarks>
			/// <value>The byte offset relative to the beginning of the view.</value>
			public override long Position {
				get {
					_ = Snapshot;
					return position;
				}
				set { Seek (value, SeekOrigin.Begin); }
			}

			/// <summary>
			/// Set the position within the view.
			/// </summary>
			/// <remarks>
			/// Both the beginning and end refer to the view rather than the entire snapshot.
			/// </remarks>
			/// <param name="offset">The byte offset from the origin.</param>
			/// <param name="origin">The reference point for the offset.</param>
			/// <returns>The new position in the view.</returns>
			/// <exception cref="System.IO.IOException">
			/// The requested position is outside the view.
			/// </exception>
			public override long Seek (long offset, SeekOrigin origin)
			{
				long basis;

				_ = Snapshot;

				switch (origin) {
				case SeekOrigin.Begin:
					basis = 0;
					break;
				case SeekOrigin.Current:
					basis = position;
					break;
				case SeekOrigin.End:
					basis = length;
					break;
				default:
					throw new ArgumentOutOfRangeException (nameof (origin));
				}

				if (offset < -basis || offset > length - basis)
					throw new IOException ("Cannot seek outside the snapshot range.");

				return position = basis + offset;
			}

			int Advance (int count)
			{
				if (count == 0)
					throw new EndOfStreamException ("Unexpected end of the OpenPGP snapshot.");

				position += count;
				return count;
			}

			/// <summary>
			/// Read bytes from the view.
			/// </summary>
			/// <remarks>
			/// A read stops at the end of the view even if more snapshot bytes are available.
			/// </remarks>
			/// <param name="buffer">The destination buffer.</param>
			/// <param name="offset">The starting offset in the buffer.</param>
			/// <param name="count">The maximum number of bytes to read.</param>
			/// <returns>The number of bytes read.</returns>
			public override int Read (byte[] buffer, int offset, int count)
			{
				var owner = Snapshot;

				ArgumentValidator.Validate (buffer, offset, count);

				count = (int) Math.Min (count, length - position);

				if (count == 0)
					return 0;

				owner.mutex.Wait ();

				try {
					owner.storage.Position = start + position;
					return Advance (owner.storage.Read (buffer, offset, count));
				} finally {
					owner.mutex.Release ();
				}
			}

			/// <summary>
			/// Asynchronously read bytes from the view.
			/// </summary>
			/// <remarks>
			/// A read stops at the end of the view even if more snapshot bytes are available.
			/// </remarks>
			/// <param name="buffer">The destination buffer.</param>
			/// <param name="offset">The starting offset in the buffer.</param>
			/// <param name="count">The maximum number of bytes to read.</param>
			/// <param name="cancellationToken">The cancellation token.</param>
			/// <returns>The number of bytes read.</returns>
			public override async Task<int> ReadAsync (byte[] buffer, int offset, int count, CancellationToken cancellationToken)
			{
				var owner = Snapshot;

				ArgumentValidator.Validate (buffer, offset, count);

				cancellationToken.ThrowIfCancellationRequested ();

				count = (int) Math.Min (count, length - position);

				if (count == 0)
					return 0;

				await owner.mutex.WaitAsync (cancellationToken).ConfigureAwait (false);

				try {
					owner.storage.Position = start + position;
					return Advance (await owner.storage.ReadAsync (buffer, offset, count, cancellationToken).ConfigureAwait (false));
				} finally {
					owner.mutex.Release ();
				}
			}

			/// <summary>
			/// Flush the view.
			/// </summary>
			/// <remarks>
			/// A read-only view has no pending writes to flush.
			/// </remarks>
			public override void Flush ()
			{
				_ = Snapshot;
			}

			/// <summary>
			/// Set the length of the view.
			/// </summary>
			/// <remarks>
			/// The range of a snapshot view is fixed when it is opened.
			/// </remarks>
			/// <param name="value">The requested length in bytes.</param>
			/// <exception cref="System.NotSupportedException">
			/// The view is read-only.
			/// </exception>
			public override void SetLength (long value)
			{
				throw new NotSupportedException ();
			}

			/// <summary>
			/// Write bytes to the view.
			/// </summary>
			/// <remarks>
			/// A snapshot cannot be modified through a view.
			/// </remarks>
			/// <param name="buffer">The source buffer.</param>
			/// <param name="offset">The starting offset in the buffer.</param>
			/// <param name="count">The number of bytes to write.</param>
			/// <exception cref="System.NotSupportedException">
			/// The view is read-only.
			/// </exception>
			public override void Write (byte[] buffer, int offset, int count)
			{
				throw new NotSupportedException ();
			}

			protected override void Dispose (bool disposing)
			{
				if (disposing)
					Interlocked.Exchange (ref snapshot, null)?.Release ();

				base.Dispose (disposing);
			}
		}
	}
}
