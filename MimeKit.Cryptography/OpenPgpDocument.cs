//
// OpenPgpDocument.cs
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
using System.Buffers;
using System.Threading;
using System.Collections;
using System.Threading.Tasks;
using System.Collections.Generic;

using MimeKit.IO;

namespace MimeKit.Cryptography {
	/// <summary>
	/// A contiguous range of bytes in an inline OpenPGP document.
	/// </summary>
	/// <remarks>
	/// A segment represents either an OpenPGP block or a nonempty gap outside the blocks.
	/// Pass its offset and length to <see cref="OpenPgpDocument.OpenRead(long,long)"/>
	/// to read the original decoded bytes.
	/// </remarks>
	public sealed class OpenPgpSegment
	{
		internal OpenPgpSegment (long offset, long length, OpenPgpBlock? block)
		{
			Offset = offset;
			Length = length;
			Block = block;
		}

		/// <summary>
		/// Get the starting offset of the segment.
		/// </summary>
		/// <remarks>
		/// The offset is relative to the first byte of the decoded document.
		/// </remarks>
		/// <value>The zero-based byte offset.</value>
		public long Offset {
			get;
		}

		/// <summary>
		/// Get the length of the segment.
		/// </summary>
		/// <remarks>
		/// The length counts decoded bytes, not characters or transfer-encoded bytes.
		/// </remarks>
		/// <value>The number of bytes in the segment.</value>
		public long Length {
			get;
		}

		/// <summary>
		/// Get the OpenPGP block represented by the segment.
		/// </summary>
		/// <remarks>
		/// A segment can represent an incomplete block. Check <see cref="OpenPgpBlock.Status"/>
		/// before attempting to process it.
		/// </remarks>
		/// <value>The block, or <see langword="null"/> for a gap outside the blocks.</value>
		public OpenPgpBlock? Block {
			get;
		}
	}

	/// <summary>
	/// Ordered inline OpenPGP blocks in a transfer-decoded document.
	/// </summary>
	/// <remarks>
	/// Discovery checks only the framing, not the contents or validity of any block.
	/// Dispose the document to release its snapshot. Open views retain their own references.
	/// </remarks>
	public sealed class OpenPgpDocument : IReadOnlyList<OpenPgpBlock>, IDisposable
	{
		readonly List<OpenPgpBlock> blocks = new List<OpenPgpBlock> ();
		readonly List<OpenPgpSegment> segments = new List<OpenPgpSegment> ();
		readonly OpenPgpSnapshot? snapshot;
		bool disposed;

		OpenPgpDocument (OpenPgpScanOptions options)
		{
			if (options.Storage != OpenPgpScanStorage.DetectionOnly)
				snapshot = new OpenPgpSnapshot (options);
			Segments = segments.AsReadOnly ();
			MaxOutputBytes = options.MaxOutputBytes;
		}

		internal long MaxOutputBytes { get; }

		internal bool IsFileBacked {
			get { return snapshot?.IsFileBacked == true; }
		}

		/// <summary>
		/// Get the length of the decoded document.
		/// </summary>
		/// <remarks>
		/// The length includes all bytes outside OpenPGP blocks, even when no blocks were found.
		/// </remarks>
		/// <value>The length of the document in bytes.</value>
		public long Length {
			get; private set;
		}

		/// <summary>
		/// Get whether the scan retained a snapshot.
		/// </summary>
		/// <remarks>
		/// A scan using <see cref="OpenPgpScanStorage.DetectionOnly"/> records the block
		/// and segment metadata without retaining the decoded bytes.
		/// </remarks>
		/// <value><see langword="true"/> if the scan retained the decoded bytes; otherwise, <see langword="false"/>.</value>
		public bool HasSnapshot {
			get { return snapshot != null; }
		}

		/// <summary>
		/// Get the number of OpenPGP blocks in the document.
		/// </summary>
		/// <remarks>
		/// The count includes incomplete blocks but excludes gaps between blocks.
		/// </remarks>
		/// <value>The number of blocks.</value>
		public int Count {
			get { return blocks.Count; }
		}

		/// <summary>
		/// Get the OpenPGP block at the specified index.
		/// </summary>
		/// <remarks>
		/// Blocks are indexed in the order in which they appear in the decoded document.
		/// </remarks>
		/// <param name="index">The zero-based block index.</param>
		/// <value>The block at the specified index.</value>
		/// <exception cref="System.ArgumentOutOfRangeException">
		/// <paramref name="index"/> is less than zero or greater than or equal to <see cref="Count"/>.
		/// </exception>
		public OpenPgpBlock this[int index] {
			get { return blocks[index]; }
		}

		/// <summary>
		/// Get the segments of the decoded document.
		/// </summary>
		/// <remarks>
		/// The segments cover every byte exactly once, in source order. Each block has
		/// its own segment, as does each nonempty gap before, between or after blocks.
		/// </remarks>
		/// <value>A read-only list of the document's segments.</value>
		public IReadOnlyList<OpenPgpSegment> Segments {
			get;
		}

		/// <summary>
		/// Get an enumerator for the OpenPGP blocks.
		/// </summary>
		/// <remarks>
		/// The enumerator visits blocks in source order. Enumerate <see cref="Segments"/>
		/// instead to include bytes outside the blocks.
		/// </remarks>
		/// <returns>An enumerator for the blocks in the document.</returns>
		public IEnumerator<OpenPgpBlock> GetEnumerator ()
		{
			return blocks.GetEnumerator ();
		}

		IEnumerator IEnumerable.GetEnumerator ()
		{
			return GetEnumerator ();
		}

		internal void CheckSnapshot ()
		{
			if (disposed)
				throw new ObjectDisposedException (nameof (OpenPgpDocument));

			if (snapshot == null)
				throw new InvalidOperationException ("The scan did not retain a snapshot.");
		}

		/// <summary>
		/// Open a read-only stream over the entire snapshot.
		/// </summary>
		/// <remarks>
		/// The stream includes the bytes outside OpenPGP blocks. It has an independent
		/// position and remains readable after the document is disposed.
		/// </remarks>
		/// <returns>A seekable stream positioned at zero, owned by the caller.</returns>
		/// <exception cref="System.InvalidOperationException">
		/// The scan did not retain a snapshot.
		/// </exception>
		/// <exception cref="System.ObjectDisposedException">
		/// The document has been disposed.
		/// </exception>
		public Stream OpenRead ()
		{
			return OpenRead (0, Length);
		}

		/// <summary>
		/// Open a read-only stream over a range of decoded bytes.
		/// </summary>
		/// <remarks>
		/// The stream is bounded to the specified range. Its position is relative to
		/// the start of the range and is independent of other streams over the snapshot.
		/// The stream remains readable after the document is disposed.
		/// </remarks>
		/// <param name="offset">The zero-based offset into the snapshot.</param>
		/// <param name="length">The number of bytes in the view.</param>
		/// <returns>A seekable stream starting at position zero, owned by the caller.</returns>
		/// <exception cref="System.ArgumentOutOfRangeException">
		/// <paramref name="offset"/> or <paramref name="length"/> is negative, or the range
		/// extends beyond the end of the snapshot.
		/// </exception>
		/// <exception cref="System.InvalidOperationException">
		/// The scan did not retain a snapshot.
		/// </exception>
		/// <exception cref="System.ObjectDisposedException">
		/// The document has been disposed.
		/// </exception>
		public Stream OpenRead (long offset, long length)
		{
			CheckSnapshot ();

			if (offset < 0 || offset > Length)
				throw new ArgumentOutOfRangeException (nameof (offset));

			if (length < 0 || length > Length - offset)
				throw new ArgumentOutOfRangeException (nameof (length));

			return snapshot!.OpenRead (offset, length);
		}

		void AddGap (long end)
		{
			var start = blocks.Count == 0 ? 0 : blocks[blocks.Count - 1].Offset + blocks[blocks.Count - 1].Length;

			if (start < end)
				segments.Add (new OpenPgpSegment (start, end - start, null));
		}

		sealed class Scanner
		{
			internal const int BufferSize = 4096;

			// Longest marker (BEGIN PGP PRIVATE KEY BLOCK) plus an optional CR.
			readonly byte[] line = new byte[38];
			readonly OpenPgpDocument document;
			readonly long maxDecodedBytes;
			readonly int maxBlocks;
			OpenPgpBlockKind kind, expected;
			long lineStart, blockStart = -1;
			long signatureStart = -1;
			int length;

			internal Scanner (OpenPgpDocument document, OpenPgpScanOptions options)
			{
				this.document = document;
				maxDecodedBytes = options.MaxDecodedBytes;
				maxBlocks = options.MaxBlocks;
			}

			internal int GetReadSize ()
			{
				long remaining = maxDecodedBytes - document.Length;

				return remaining < BufferSize ? (int) remaining + 1 : BufferSize;
			}

			void FinishBlock (long end, OpenPgpBlockStatus status)
			{
				var block = new OpenPgpBlock (document, kind, status, blockStart, end - blockStart, signatureStart);

				document.AddGap (blockStart);
				document.blocks.Add (block);
				document.segments.Add (new OpenPgpSegment (block.Offset, block.Length, block));
				blockStart = signatureStart = -1;
			}

			void ScanLine (long end, bool newline)
			{
				if (length == 0 || length > line.Length)
					return;

				if (newline && line[length - 1] == '\r')
					length--;

				if (!OpenPgpDetectionFilter.TryMatchMarker (line.AsSpan (0, length), out var marker, out var isEnd))
					return;

				if (isEnd) {
					if (blockStart >= 0)
						FinishBlock (end, marker == expected ? OpenPgpBlockStatus.Complete : OpenPgpBlockStatus.Malformed);

					return;
				}

				if (blockStart >= 0) {
					if (expected == OpenPgpBlockKind.SignedMessage && marker == OpenPgpBlockKind.Signature) {
						signatureStart = lineStart;
						expected = marker;
						return;
					}

					FinishBlock (lineStart, OpenPgpBlockStatus.Interrupted);
				}

				if (document.Count >= maxBlocks)
					throw new InvalidDataException ("The OpenPGP document exceeds MaxBlocks.");

				blockStart = lineStart;
				kind = expected = marker;
			}

			internal void Scan (ReadOnlySpan<byte> input)
			{
				if (input.Length > maxDecodedBytes - document.Length)
					throw new InvalidDataException ("The OpenPGP document exceeds MaxDecodedBytes.");

				while (!input.IsEmpty) {
					int lf = input.IndexOf ((byte) '\n');
					int count = lf < 0 ? input.Length : lf;

					if (count <= line.Length - length) {
						input.Slice (0, count).CopyTo (line.AsSpan (length));
						length += count;
					} else {
						length = line.Length + 1;
					}

					document.Length += count;

					if (lf < 0)
						break;

					ScanLine (++document.Length, true);
					lineStart = document.Length;
					length = 0;

					input = input.Slice (lf + 1);
				}
			}

			internal void Finish ()
			{
				ScanLine (document.Length, false);

				if (blockStart >= 0)
					FinishBlock (document.Length, OpenPgpBlockStatus.Truncated);

				document.AddGap (document.Length);
			}
		}

		static OpenPgpScanOptions ValidateArguments (Stream decoded, OpenPgpScanOptions? options, CancellationToken cancellationToken)
		{
			if (decoded == null)
				throw new ArgumentNullException (nameof (decoded));

			if (!decoded.CanRead)
				throw new ArgumentException ("The stream must be readable.", nameof (decoded));

			cancellationToken.ThrowIfCancellationRequested ();

			return options?.Copy () ?? new OpenPgpScanOptions ();
		}

		/// <summary>
		/// Discover inline OpenPGP blocks in a transfer-decoded stream.
		/// </summary>
		/// <remarks>
		/// Reads from the current position to the end of the stream without seeking or
		/// closing it. Offset zero refers to the first byte read. Dispose the returned
		/// document when it is no longer needed.
		/// </remarks>
		/// <param name="decoded">The transfer-decoded input stream.</param>
		/// <param name="options">The scan options, or <see langword="null"/> to use the defaults.</param>
		/// <param name="cancellationToken">The cancellation token.</param>
		/// <returns>A document containing the detected blocks in source order.</returns>
		/// <exception cref="System.ArgumentNullException">
		/// <paramref name="decoded"/> is <see langword="null"/>.
		/// </exception>
		/// <exception cref="System.ArgumentException">
		/// <paramref name="decoded"/> is not readable.
		/// </exception>
		/// <exception cref="System.IO.InvalidDataException">
		/// The decoded length or number of blocks exceeds the configured limit.
		/// </exception>
		/// <exception cref="System.IO.IOException">
		/// An I/O error occurred.
		/// </exception>
		/// <exception cref="System.OperationCanceledException">
		/// The operation was canceled via the cancellation token.
		/// </exception>
		public static OpenPgpDocument Scan (Stream decoded, OpenPgpScanOptions? options = null, CancellationToken cancellationToken = default)
		{
			options = ValidateArguments (decoded, options, cancellationToken);

			var document = new OpenPgpDocument (options);
			var scanner = new Scanner (document, options);
			var buffer = ArrayPool<byte>.Shared.Rent (Scanner.BufferSize);

			try {
				while (true) {
					cancellationToken.ThrowIfCancellationRequested ();

					int count = scanner.GetReadSize ();
					int n;

					if (decoded is ICancellableStream cancellable)
						n = cancellable.Read (buffer, 0, count, cancellationToken);
					else
						n = decoded.Read (buffer, 0, count);

					if (n == 0)
						break;

					scanner.Scan (buffer.AsSpan (0, n));
					document.snapshot?.Append (buffer, n);
				}

				scanner.Finish ();
				document.snapshot?.Flush ();

				cancellationToken.ThrowIfCancellationRequested ();

				return document;
			} catch {
				document.Dispose ();
				throw;
			} finally {
				ArrayPool<byte>.Shared.Return (buffer, true);
			}
		}

		/// <summary>
		/// Asynchronously discover inline OpenPGP blocks in a transfer-decoded stream.
		/// </summary>
		/// <remarks>
		/// Reads from the current position to the end of the stream without seeking or
		/// closing it. Offset zero refers to the first byte read. Dispose the returned
		/// document when it is no longer needed.
		/// </remarks>
		/// <param name="decoded">The transfer-decoded input stream.</param>
		/// <param name="options">The scan options, or <see langword="null"/> to use the defaults.</param>
		/// <param name="cancellationToken">The cancellation token.</param>
		/// <returns>A document containing the detected blocks in source order.</returns>
		/// <exception cref="System.ArgumentNullException">
		/// <paramref name="decoded"/> is <see langword="null"/>.
		/// </exception>
		/// <exception cref="System.ArgumentException">
		/// <paramref name="decoded"/> is not readable.
		/// </exception>
		/// <exception cref="System.IO.InvalidDataException">
		/// The decoded length or number of blocks exceeds the configured limit.
		/// </exception>
		/// <exception cref="System.IO.IOException">
		/// An I/O error occurred.
		/// </exception>
		/// <exception cref="System.OperationCanceledException">
		/// The operation was canceled via the cancellation token.
		/// </exception>
		public static async Task<OpenPgpDocument> ScanAsync (Stream decoded, OpenPgpScanOptions? options = null, CancellationToken cancellationToken = default)
		{
			options = ValidateArguments (decoded, options, cancellationToken);

			var document = new OpenPgpDocument (options);
			var scanner = new Scanner (document, options);
			var buffer = ArrayPool<byte>.Shared.Rent (Scanner.BufferSize);

			try {
				while (true) {
					cancellationToken.ThrowIfCancellationRequested ();

					int count = scanner.GetReadSize ();
					int n = await decoded.ReadAsync (buffer, 0, count, cancellationToken).ConfigureAwait (false);

					if (n == 0)
						break;

					scanner.Scan (buffer.AsSpan (0, n));

					if (document.snapshot != null)
						await document.snapshot.AppendAsync (buffer, n, cancellationToken).ConfigureAwait (false);
				}

				scanner.Finish ();

				if (document.snapshot != null)
					await document.snapshot.FlushAsync (cancellationToken).ConfigureAwait (false);

				cancellationToken.ThrowIfCancellationRequested ();

				return document;
			} catch {
				document.Dispose ();
				throw;
			} finally {
				ArrayPool<byte>.Shared.Return (buffer, true);
			}
		}

		/// <summary>
		/// Release the document's reference to the snapshot.
		/// </summary>
		/// <remarks>
		/// Disposing the document prevents new streams from being opened and blocks from
		/// being processed. Existing streams retain the snapshot until they are disposed.
		/// </remarks>
		public void Dispose ()
		{
			disposed = true;
			snapshot?.Dispose ();
		}
	}
}
