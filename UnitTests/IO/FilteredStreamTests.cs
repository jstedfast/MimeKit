//
// FilteredStreamTests.cs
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

using System.Text;

using MimeKit;
using MimeKit.IO;
using MimeKit.IO.Filters;

namespace UnitTests.IO {
	[TestFixture]
	public class FilteredStreamTests
	{
		static readonly string DataDir = Path.Combine (TestHelper.ProjectDir, "TestData", "encoders");

		[Test]
		public void TestObjectDisposedExceptions ()
		{
			var filtered = new FilteredStream (new MemoryStream ());
			filtered.Dispose ();

			byte[] buf = new byte[1024];
			Assert.Throws<ObjectDisposedException> (() => _ = filtered.Read (buf, 0, buf.Length));
			Assert.ThrowsAsync<ObjectDisposedException> (() => filtered.ReadAsync (buf, 0, buf.Length));
			Assert.Throws<ObjectDisposedException> (() => filtered.Write (buf, 0, buf.Length));
			Assert.ThrowsAsync<ObjectDisposedException> (() => filtered.WriteAsync (buf, 0, buf.Length));
			Assert.Throws<ObjectDisposedException> (filtered.Flush);
			Assert.ThrowsAsync<ObjectDisposedException> (filtered.FlushAsync);

			Assert.Throws<ObjectDisposedException> (() => filtered.Add (DecoderFilter.Create (ContentEncoding.Base64)));
			Assert.Throws<ObjectDisposedException> (() => filtered.Remove (DecoderFilter.Create (ContentEncoding.Base64)));
			Assert.Throws<ObjectDisposedException> (() => filtered.Contains (DecoderFilter.Create (ContentEncoding.Base64)));
		}

		[Test]
		public void TestCanReadWriteSeekTimeout ()
		{
			var buffer = new byte[1024];

			using (var filtered = new FilteredStream (new CanReadWriteSeekStream (true, false, false, false))) {
				Assert.That (filtered.CanRead, Is.True);
				Assert.That (filtered.CanWrite, Is.False);
				Assert.That (filtered.CanSeek, Is.False);
				Assert.That (filtered.CanTimeout, Is.False);

				Assert.Throws<NotImplementedException> (() => _ = filtered.Read (buffer, 0, buffer.Length));
				Assert.Throws<NotSupportedException> (() => filtered.Write (buffer, 0, buffer.Length));
				Assert.Throws<NotSupportedException> (() => filtered.Seek (0, SeekOrigin.End));
			}

			using (var filtered = new FilteredStream (new CanReadWriteSeekStream (false, true, false, false))) {
				Assert.That (filtered.CanRead, Is.False);
				Assert.That (filtered.CanWrite, Is.True);
				Assert.That (filtered.CanSeek, Is.False);
				Assert.That (filtered.CanTimeout, Is.False);

				Assert.Throws<NotSupportedException> (() => _ = filtered.Read (buffer, 0, buffer.Length));
				Assert.Throws<NotImplementedException> (() => filtered.Write (buffer, 0, buffer.Length));
				Assert.Throws<NotSupportedException> (() => filtered.Seek (0, SeekOrigin.End));
			}

			using (var filtered = new FilteredStream (new CanReadWriteSeekStream (false, false, true, false))) {
				Assert.That (filtered.CanRead, Is.False);
				Assert.That (filtered.CanWrite, Is.False);
				Assert.That (filtered.CanSeek, Is.False);  // FilteredStream can never seek
				Assert.That (filtered.CanTimeout, Is.False);

				Assert.Throws<NotSupportedException> (() => _ = filtered.Read (buffer, 0, buffer.Length));
				Assert.Throws<NotSupportedException> (() => filtered.Write (buffer, 0, buffer.Length));
				Assert.Throws<NotSupportedException> (() => filtered.Seek (0, SeekOrigin.End)); // FilteredStream can never seek
			}
		}

		[Test]
		public void TestGetSetTimeouts ()
		{
			using (var filtered = new FilteredStream (new TimeoutStream ())) {
				Assert.That (filtered.ReadTimeout, Is.EqualTo (0));
				Assert.That (filtered.WriteTimeout, Is.EqualTo (0));

				filtered.ReadTimeout = 10;
				Assert.That (filtered.ReadTimeout, Is.EqualTo (10));

				filtered.WriteTimeout = 100;
				Assert.That (filtered.WriteTimeout, Is.EqualTo (100));
			}
		}

		[Test]
		public void TestRead ()
		{
			using (var original = new MemoryStream ()) {
				using (var file = File.OpenRead (Path.Combine (DataDir, "photo.jpg")))
					file.CopyTo (original, 4096);

				using (var decoded = new MemoryStream ()) {
					using (var file = File.OpenRead (Path.Combine (DataDir, "photo.b64"))) {
						using (var filtered = new FilteredStream (file)) {
							filtered.Add (DecoderFilter.Create (ContentEncoding.Base64));
							filtered.CopyTo (decoded, 4096);
						}
					}

					var buf0 = original.GetBuffer ();
					var buf1 = decoded.GetBuffer ();
					int n = (int) original.Length;

					Assert.That (decoded.Length, Is.EqualTo (original.Length), "Decoded length is incorrect.");

					for (int i = 0; i < n; i++)
						Assert.That (buf1[i], Is.EqualTo (buf0[i]), $"The byte at offset {i} does not match.");
				}
			}
		}

		[Test]
		public async Task TestReadAsync ()
		{
			using (var original = new MemoryStream ()) {
				using (var file = File.OpenRead (Path.Combine (DataDir, "photo.jpg")))
					file.CopyTo (original, 4096);

				using (var decoded = new MemoryStream ()) {
					using (var file = File.OpenRead (Path.Combine (DataDir, "photo.b64"))) {
						using (var filtered = new FilteredStream (file)) {
							filtered.Add (DecoderFilter.Create (ContentEncoding.Base64));
							await filtered.CopyToAsync (decoded, 4096);
						}
					}

					var buf0 = original.GetBuffer ();
					var buf1 = decoded.GetBuffer ();
					int n = (int) original.Length;

					Assert.That (decoded.Length, Is.EqualTo (original.Length), "Decoded length is incorrect.");

					for (int i = 0; i < n; i++)
						Assert.That (buf1[i], Is.EqualTo (buf0[i]), $"The byte at offset {i} does not match.");
				}
			}
		}

		[Test]
		public void TestReadFlushesFiltersAtEndOfStream ([Values (1, 2, 4096)] int chunkSize)
		{
			var input = Encoding.ASCII.GetBytes ("a\r\n\r\nb\r");

			using (var source = new ChunkedReadStream (input, chunkSize)) {
				using (var filtered = new FilteredStream (source)) {
					using (var output = new MemoryStream ()) {
						filtered.Add (new Dos2UnixFilter (true));
						filtered.CopyTo (output, 4096);

						// Note: Dos2Unix holds back the trailing '\r' until the filter is flushed
						Assert.That (Encoding.ASCII.GetString (output.ToArray ()), Is.EqualTo ("a\n\nb\n"));
						Assert.That (filtered.Read (new byte[16], 0, 16), Is.EqualTo (0), "Read after EOF");
					}
				}
			}
		}

		[Test]
		public async Task TestReadFlushesFiltersAtEndOfStreamAsync ([Values (1, 2, 4096)] int chunkSize)
		{
			var input = Encoding.ASCII.GetBytes ("a\r\n\r\nb\r");

			using (var source = new ChunkedReadStream (input, chunkSize)) {
				using (var filtered = new FilteredStream (source)) {
					using (var output = new MemoryStream ()) {
						filtered.Add (new Dos2UnixFilter (true));
						await filtered.CopyToAsync (output, 4096);

						// Note: Dos2Unix holds back the trailing '\r' until the filter is flushed
						Assert.That (Encoding.ASCII.GetString (output.ToArray ()), Is.EqualTo ("a\n\nb\n"));
						Assert.That (await filtered.ReadAsync (new byte[16], 0, 16), Is.EqualTo (0), "ReadAsync after EOF");
					}
				}
			}
		}

		[Test]
		public void TestWrite ()
		{
			using (var original = new MemoryStream ()) {
				using (var file = File.OpenRead (Path.Combine (DataDir, "photo.jpg")))
					file.CopyTo (original, 4096);

				using (var decoded = new MemoryStream ()) {
					using (var file = File.OpenRead (Path.Combine (DataDir, "photo.b64"))) {
						using (var filtered = new FilteredStream (decoded)) {
							filtered.Add (DecoderFilter.Create (ContentEncoding.Base64));
							file.CopyTo (filtered, 4096);
							filtered.Flush ();
						}
					}

					var buf0 = original.GetBuffer ();
					var buf1 = decoded.GetBuffer ();
					int n = (int) original.Length;

					Assert.That (decoded.Length, Is.EqualTo (original.Length), "Decoded length is incorrect.");

					for (int i = 0; i < n; i++)
						Assert.That (buf1[i], Is.EqualTo (buf0[i]), $"The byte at offset {i} does not match.");
				}
			}
		}

		[Test]
		public async Task TestWriteAsync ()
		{
			using (var original = new MemoryStream ()) {
				using (var file = File.OpenRead (Path.Combine (DataDir, "photo.jpg")))
					file.CopyTo (original, 4096);

				using (var decoded = new MemoryStream ()) {
					using (var file = File.OpenRead (Path.Combine (DataDir, "photo.b64"))) {
						using (var filtered = new FilteredStream (decoded)) {
							filtered.Add (DecoderFilter.Create (ContentEncoding.Base64));
							await file.CopyToAsync (filtered, 4096);
							await filtered.FlushAsync ();
						}
					}

					var buf0 = original.GetBuffer ();
					var buf1 = decoded.GetBuffer ();
					int n = (int) original.Length;

					Assert.That (decoded.Length, Is.EqualTo (original.Length), "Decoded length is incorrect.");

					for (int i = 0; i < n; i++)
						Assert.That (buf1[i], Is.EqualTo (buf0[i]), $"The byte at offset {i} does not match.");
				}
			}
		}

		[Test]
		public void TestSetLength ()
		{
			using (var memory = new MemoryStream ()) {
				using (var filtered = new FilteredStream (memory)) {
					Assert.Throws<NotSupportedException> (() => filtered.SetLength (500));
				}
			}
		}
	}
}
