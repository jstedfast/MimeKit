//
// OpenPgpDocumentTests.cs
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
using MimeKit.Cryptography;

using UnitTests.IO;

namespace UnitTests.Cryptography {
	[TestFixture]
	public class OpenPgpDocumentTests
	{
		const string Begin = "-----BEGIN PGP MESSAGE-----";
		const string Message = Begin + "\r\nabc\r\n-----END PGP MESSAGE-----\r\n";
		const string Signature = "-----BEGIN PGP SIGNATURE-----\nabc\n-----END PGP SIGNATURE-----\n";
		const string Signed = "-----BEGIN PGP SIGNED MESSAGE-----\nHash: SHA256\n\ntext\n" + Signature;
		const string Public = "-----BEGIN PGP PUBLIC KEY BLOCK-----\nabc\n-----END PGP PUBLIC KEY BLOCK-----\n";
		const string Private = "-----BEGIN PGP PRIVATE KEY BLOCK-----\r\nabc\n-----END PGP PRIVATE KEY BLOCK-----\n";
		const string Prefix = "é\0bytes \r\n flowed \r\n";
		const string Source = Prefix + Signed + "gap\n" + Message + Public + Private + Signature + "suffix";

		static TextPart CreateTextPart (ContentEncoding encoding, out byte[] encoded)
		{
			var bytes = Encoding.UTF8.GetBytes (Source);

			switch (encoding) {
			case ContentEncoding.Base64:
				encoded = Encoding.ASCII.GetBytes (Convert.ToBase64String (bytes));
				break;
			case ContentEncoding.QuotedPrintable:
				encoded = Encoding.ASCII.GetBytes (Source.Replace ("é\0", "=C3=A9=00").Replace ("-", "=2D"));
				break;
			default:
				encoded = bytes;
				break;
			}

			var part = new TextPart ("plain") {
				Content = new MimeContent (new ChunkedReadStream (encoded, 1), encoding),
				ContentTransferEncoding = encoding
			};
			part.ContentType.Charset = "iso-8859-1";
			part.ContentType.Parameters["format"] = "flowed";
			return part;
		}

		static byte[] GetHeaderBytes (HeaderList headers)
		{
			using var stream = new MemoryStream ();
			headers.WriteTo (stream);

			return stream.ToArray ();
		}

		static void AssertDecodedSegments (OpenPgpDocument doc)
		{
			Assert.That (doc.HasSnapshot, Is.True);
			Assert.That (doc.Length, Is.EqualTo (Encoding.UTF8.GetByteCount (Source)));
			Assert.That (doc.Select (b => b.Kind), Is.EqualTo (new[] { OpenPgpBlockKind.SignedMessage, OpenPgpBlockKind.Message,
				OpenPgpBlockKind.PublicKey, OpenPgpBlockKind.PrivateKey, OpenPgpBlockKind.Signature }));
			Assert.That (doc.Segments.Count, Is.EqualTo (8));
			long offset = 0;
			int index = 0;
			foreach (var segment in doc.Segments) {
				Assert.That (segment.Offset, Is.EqualTo (offset));
				Assert.That (segment.Length, Is.Positive);
				offset += segment.Length;
				if (segment.Block != null) {
					var block = doc[index++];
					Assert.That (segment.Block, Is.SameAs (block));
					Assert.That (block.Status, Is.EqualTo (OpenPgpBlockStatus.Complete));
					Assert.That (block.Offset, Is.EqualTo (segment.Offset));
					Assert.That (block.Length, Is.EqualTo (segment.Length));
				}
			}
			Assert.That (offset, Is.EqualTo (doc.Length));
			Assert.That (doc[0].Offset, Is.EqualTo (Encoding.UTF8.GetByteCount (Prefix)));
			Assert.That (doc.Select (b => b.Length), Is.EqualTo (new[] { Signed.Length, Message.Length, Public.Length, Private.Length, Signature.Length }));
		}

		[Test]
		public void TestDecodedSegments ([Values (ContentEncoding.EightBit, ContentEncoding.Base64, ContentEncoding.QuotedPrintable)] ContentEncoding encoding)
		{
			using var part = CreateTextPart (encoding, out var encoded);
			var headers = GetHeaderBytes (part.Headers);
			var original = part.Content;
			using var doc = part.ScanOpenPgp ();
			Assert.That (part.Content, Is.SameAs (original));
			Assert.That (GetHeaderBytes (part.Headers), Is.EqualTo (headers));
			part.Dispose ();
			Array.Clear (encoded);

			AssertDecodedSegments (doc);
			using var copy = new MemoryStream ();
			foreach (var segment in doc.Segments) {
				using var view = segment.Block?.OpenRead () ?? doc.OpenRead (segment.Offset, segment.Length);
				Assert.That (view.Length, Is.EqualTo (segment.Length));
				view.CopyTo (copy);
			}
			Assert.That (copy.ToArray (), Is.EqualTo (Encoding.UTF8.GetBytes (Source)));
		}

		[Test]
		public async Task TestDecodedSegmentsAsync ([Values (ContentEncoding.EightBit, ContentEncoding.Base64, ContentEncoding.QuotedPrintable)] ContentEncoding encoding)
		{
			using var part = CreateTextPart (encoding, out var encoded);
			var headers = GetHeaderBytes (part.Headers);
			var original = part.Content;
			using var doc = await part.ScanOpenPgpAsync ();
			Assert.That (part.Content, Is.SameAs (original));
			Assert.That (GetHeaderBytes (part.Headers), Is.EqualTo (headers));
			part.Dispose ();
			Array.Clear (encoded);

			AssertDecodedSegments (doc);
			using var copy = new MemoryStream ();
			foreach (var segment in doc.Segments) {
				using var view = segment.Block?.OpenRead () ?? doc.OpenRead (segment.Offset, segment.Length);
				Assert.That (view.Length, Is.EqualTo (segment.Length));
				await view.CopyToAsync (copy);
			}
			Assert.That (copy.ToArray (), Is.EqualTo (Encoding.UTF8.GetBytes (Source)));
		}

		static readonly string[] PlainText = {
			"", "> " + Message, "- " + Message, " " + Message, Begin + " \n", Begin + "\r",
			Begin.ToLowerInvariant (), Begin + "\rabc\r-----END PGP MESSAGE-----", "-----BEGIN PGP UNKNOWN-----\n"
		};
		static readonly string LongPrefix = new string ('x', 65520) + "\n";
		const string Interrupted = Begin + "\nabc\n";
		const string Malformed = "-----BEGIN PGP SIGNED MESSAGE-----\n\n-----END PGP SIGNATURE-----\n";

		static NonSeekableStream CreateRecoveryStream (int chunk)
		{
			var bytes = Encoding.ASCII.GetBytes ("skip" + LongPrefix + Interrupted + Malformed + Signed + Message.TrimEnd ('\n'));
			return new NonSeekableStream (new ChunkedReadStream (bytes, chunk) { Position = 4 });
		}

		static void AssertRecovery (NonSeekableStream input, OpenPgpDocument doc)
		{
			Assert.That (input.IsDisposed, Is.False);
			Assert.That (doc.Select (b => b.Status), Is.EqualTo (new[] { OpenPgpBlockStatus.Interrupted, OpenPgpBlockStatus.Malformed,
				OpenPgpBlockStatus.Complete, OpenPgpBlockStatus.Truncated }));
			Assert.That (doc.Select (b => b.Length), Is.EqualTo (new[] { Interrupted.Length, Malformed.Length, Signed.Length, Message.Length - 1 }));
			Assert.That (doc[0].Offset, Is.EqualTo (LongPrefix.Length));
			Assert.That (doc[1].Offset, Is.EqualTo (LongPrefix.Length + Interrupted.Length));
		}

		[Test]
		public void TestRecovery ([Values (1, 4096)] int chunk)
		{
			foreach (var text in PlainText) {
				using var plain = OpenPgpDocument.Scan (new ChunkedReadStream (Encoding.ASCII.GetBytes (text), chunk));
				Assert.That (plain.Count, Is.Zero);
				Assert.That (plain.Segments.Count, Is.EqualTo (text.Length == 0 ? 0 : 1));
				using var view = plain.OpenRead ();
				Assert.That (view.Length, Is.EqualTo (text.Length));
			}

			using var input = CreateRecoveryStream (chunk);
			using var doc = OpenPgpDocument.Scan (input);
			AssertRecovery (input, doc);
			foreach (var text in new[] { Begin, Message.TrimEnd () }) {
				using var eof = OpenPgpDocument.Scan (new ChunkedReadStream (Encoding.ASCII.GetBytes (text), chunk));
				Assert.That (eof[0].Status, Is.EqualTo (text == Begin ? OpenPgpBlockStatus.Truncated : OpenPgpBlockStatus.Complete));
				Assert.That (eof[0].Length, Is.EqualTo (text.Length));
			}
		}

		[Test]
		public async Task TestRecoveryAsync ([Values (1, 4096)] int chunk)
		{
			foreach (var text in PlainText) {
				using var plain = await OpenPgpDocument.ScanAsync (new ChunkedReadStream (Encoding.ASCII.GetBytes (text), chunk));
				Assert.That (plain.Count, Is.Zero);
				Assert.That (plain.Segments.Count, Is.EqualTo (text.Length == 0 ? 0 : 1));
				using var view = plain.OpenRead ();
				Assert.That (view.Length, Is.EqualTo (text.Length));
			}

			using var input = CreateRecoveryStream (chunk);
			using var doc = await OpenPgpDocument.ScanAsync (input);
			AssertRecovery (input, doc);
			foreach (var text in new[] { Begin, Message.TrimEnd () }) {
				using var eof = await OpenPgpDocument.ScanAsync (new ChunkedReadStream (Encoding.ASCII.GetBytes (text), chunk));
				Assert.That (eof[0].Status, Is.EqualTo (text == Begin ? OpenPgpBlockStatus.Truncated : OpenPgpBlockStatus.Complete));
				Assert.That (eof[0].Length, Is.EqualTo (text.Length));
			}
		}

		static void AssertViews (OpenPgpDocument doc, Stream second, int delta)
		{
			Assert.That (doc.IsFileBacked, Is.EqualTo (delta > 0));
			using var first = doc[0].OpenRead ();
			using var empty = doc.OpenRead (doc.Length, 0);
			doc.Dispose ();
			doc.Dispose ();
			Assert.Throws<ObjectDisposedException> (() => doc.OpenRead ());
			Assert.Throws<ObjectDisposedException> (() => doc[0].OpenRead ());
			Assert.That (empty.ReadByte (), Is.EqualTo (-1));
			Assert.That (first.CanWrite, Is.False);
			Assert.Throws<NotSupportedException> (() => first.WriteByte (0));
			Assert.Throws<IOException> (() => first.Seek (long.MaxValue, SeekOrigin.End));
			Assert.Throws<IOException> (() => first.Seek (long.MinValue, SeekOrigin.Current));
			Assert.That (first.ReadByte (), Is.EqualTo ((int) '-'));
			Assert.That (second.ReadByte (), Is.EqualTo ((int) 'x'));
			Assert.That (first.Position, Is.EqualTo (1));
			first.Seek (5, SeekOrigin.Begin);
			Assert.That (first.ReadByte (), Is.EqualTo ((int) 'B'));
			first.Seek (-1, SeekOrigin.End);
			Assert.That (first.ReadByte (), Is.EqualTo (10));
			Assert.That (first.ReadByte (), Is.EqualTo (-1));
			first.Dispose ();
			Assert.Throws<ObjectDisposedException> (() => first.ReadByte ());
			second.Position = 0;
		}

		[Test]
		public void TestViews ([Values (-1, 0, 1)] int delta)
		{
			const int threshold = 8192;
			var options = new OpenPgpScanOptions { Storage = OpenPgpScanStorage.Buffered, MemoryThreshold = threshold };
			var text = new string ('x', threshold + delta - Message.Length - 1) + "\n" + Message;
			using var doc = OpenPgpDocument.Scan (new MemoryStream (Encoding.ASCII.GetBytes (text)), options);
			using var second = doc.OpenRead ();
			AssertViews (doc, second, delta);
			using var copy = new MemoryStream ();
			second.CopyTo (copy);
			Assert.That (Encoding.ASCII.GetString (copy.ToArray ()), Is.EqualTo (text));
		}

		[Test]
		public async Task TestViewsAsync ([Values (-1, 0, 1)] int delta)
		{
			const int threshold = 8192;
			var options = new OpenPgpScanOptions { Storage = OpenPgpScanStorage.Buffered, MemoryThreshold = threshold };
			var text = new string ('x', threshold + delta - Message.Length - 1) + "\n" + Message;
			using var doc = await OpenPgpDocument.ScanAsync (new MemoryStream (Encoding.ASCII.GetBytes (text)), options);
			using var second = doc.OpenRead ();
			AssertViews (doc, second, delta);
			using var copy = new MemoryStream ();
			await second.CopyToAsync (copy);
			Assert.That (Encoding.ASCII.GetString (copy.ToArray ()), Is.EqualTo (text));
		}

		static void AssertLimits (OpenPgpDocument doc, OpenPgpScanStorage storage)
		{
			Assert.That (doc.Count, Is.EqualTo (2));
			Assert.That (doc.Segments.Count, Is.EqualTo (2));
			Assert.That (doc.HasSnapshot, Is.EqualTo (storage != OpenPgpScanStorage.DetectionOnly));
			if (!doc.HasSnapshot) {
				Assert.Throws<InvalidOperationException> (() => doc.OpenRead ());
				Assert.Throws<InvalidOperationException> (() => doc[0].OpenRead ());
			}
		}

		[Test]
		public void TestLimits ([Values] OpenPgpScanStorage storage)
		{
			var bytes = Encoding.ASCII.GetBytes (Message + Begin);
			var options = new OpenPgpScanOptions { Storage = storage, MaxDecodedBytes = bytes.Length, MaxBlocks = 2 };
			using var doc = OpenPgpDocument.Scan (new MemoryStream (bytes), options);
			AssertLimits (doc, storage);
			options.MaxBlocks--;
			Assert.Throws<InvalidDataException> (() => OpenPgpDocument.Scan (new MemoryStream (bytes), options));
			options.MaxBlocks++;
			options.MaxDecodedBytes--;
			Assert.Throws<InvalidDataException> (() => OpenPgpDocument.Scan (new MemoryStream (bytes), options));
			Assert.Catch<OperationCanceledException> (() => OpenPgpDocument.Scan (new MemoryStream (bytes), options, new CancellationToken (true)));
		}

		[Test]
		public async Task TestLimitsAsync ([Values] OpenPgpScanStorage storage)
		{
			var bytes = Encoding.ASCII.GetBytes (Message + Begin);
			var options = new OpenPgpScanOptions { Storage = storage, MaxDecodedBytes = bytes.Length, MaxBlocks = 2 };
			using var doc = await OpenPgpDocument.ScanAsync (new MemoryStream (bytes), options);
			AssertLimits (doc, storage);
			options.MaxBlocks--;
			Assert.ThrowsAsync<InvalidDataException> (() => OpenPgpDocument.ScanAsync (new MemoryStream (bytes), options));
			options.MaxBlocks++;
			options.MaxDecodedBytes--;
			Assert.ThrowsAsync<InvalidDataException> (() => OpenPgpDocument.ScanAsync (new MemoryStream (bytes), options));
			Assert.CatchAsync<OperationCanceledException> (() => OpenPgpDocument.ScanAsync (new MemoryStream (bytes), options, new CancellationToken (true)));
		}

		[Test]
		public void TestProcessingRequiresSnapshotAndCompleteMessage ()
		{
			using var ctx = new DummyOpenPgpContext (Path.Combine (Path.GetTempPath (), Guid.NewGuid ().ToString ())) { AutoKeyRetrieve = false };
			using var doc = OpenPgpDocument.Scan (new MemoryStream (Encoding.ASCII.GetBytes (Signature + Private + Public + Begin)));
			using var detection = OpenPgpDocument.Scan (new MemoryStream (Encoding.ASCII.GetBytes (Message)),
				new OpenPgpScanOptions { Storage = OpenPgpScanStorage.DetectionOnly });
			foreach (var block in doc.Concat (detection)) {
				Assert.Throws<InvalidOperationException> (() => block.InspectMessage ());
				Assert.ThrowsAsync<InvalidOperationException> (() => block.InspectMessageAsync ());
				Assert.Throws<InvalidOperationException> (() => block.VerifyTo (ctx, Stream.Null));
				Assert.ThrowsAsync<InvalidOperationException> (() => block.VerifyToAsync (ctx, Stream.Null));
				Assert.Throws<InvalidOperationException> (() => block.DecryptTo (ctx, Stream.Null));
				Assert.ThrowsAsync<InvalidOperationException> (() => block.DecryptToAsync (ctx, Stream.Null));
			}
			using var invalid = OpenPgpDocument.Scan (new MemoryStream (Encoding.ASCII.GetBytes (Begin + "\n\n-----END PGP MESSAGE-----")));
			Assert.Throws<FormatException> (() => invalid[0].InspectMessage ());
			Assert.ThrowsAsync<FormatException> (() => invalid[0].InspectMessageAsync ());
			var token = new CancellationToken (true);
			Assert.Catch<OperationCanceledException> (() => invalid[0].InspectMessage (token));
			Assert.CatchAsync<OperationCanceledException> (() => invalid[0].InspectMessageAsync (token));
			Assert.Catch<OperationCanceledException> (() => invalid[0].VerifyTo (ctx, Stream.Null, token));
			Assert.CatchAsync<OperationCanceledException> (() => invalid[0].DecryptToAsync (ctx, Stream.Null, token));
			invalid.Dispose ();
			Assert.Throws<ObjectDisposedException> (() => invalid[0].InspectMessage ());
			Assert.Throws<ObjectDisposedException> (() => invalid[0].DecryptTo (ctx, Stream.Null));
			Assert.ThrowsAsync<ObjectDisposedException> (() => invalid[0].VerifyToAsync (ctx, Stream.Null));
		}

		static void AssertSpillLifetime (OpenPgpDocument doc, Stream temporary)
		{
			var block = doc[0];
			using var first = block.OpenRead ();
			using var second = doc.OpenRead ();
			doc.Dispose ();
			second.Dispose ();
			Assert.That (temporary.CanRead, Is.True);
			first.Dispose ();
			Assert.That (temporary.CanRead, Is.False);
			Assert.Throws<ObjectDisposedException> (() => block.OpenRead ());
		}

		[Test]
		public void TestSpillLifetime ()
		{
			using var temporary = new MemoryStream ();
			var options = new OpenPgpScanOptions { Storage = OpenPgpScanStorage.Buffered, MemoryThreshold = 1, TemporaryStreamFactory = () => temporary };
			using var doc = OpenPgpDocument.Scan (new MemoryStream (Encoding.ASCII.GetBytes (Message)), options);
			AssertSpillLifetime (doc, temporary);
		}

		[Test]
		public async Task TestSpillLifetimeAsync ()
		{
			using var temporary = new MemoryStream ();
			var options = new OpenPgpScanOptions { Storage = OpenPgpScanStorage.Buffered, MemoryThreshold = 1, TemporaryStreamFactory = () => temporary };
			using var doc = await OpenPgpDocument.ScanAsync (new MemoryStream (Encoding.ASCII.GetBytes (Message)), options);
			AssertSpillLifetime (doc, temporary);
		}

		[Test]
		public void TestSpillErrors ()
		{
			using var failure = new ThrowingWriteStream ();
			var options = new OpenPgpScanOptions { Storage = OpenPgpScanStorage.Buffered, MemoryThreshold = 4096, TemporaryStreamFactory = () => failure };
			Assert.Throws<IOException> (() => OpenPgpDocument.Scan (new MemoryStream (new byte[8192]), options));
			Assert.That (failure.IsDisposed, Is.True);
			using var temporary = new MemoryStream ();
			options.TemporaryStreamFactory = () => temporary;
			using var source = new ThrowingReadStream (new byte[8192], 5000);
			Assert.Throws<IOException> (() => OpenPgpDocument.Scan (source, options));
			Assert.That (source.IsDisposed, Is.False);
			Assert.That (temporary.CanRead, Is.False);

			using var cancel = new CancellationTokenSource ();
			using var partial = new MemoryStream ();
			options.TemporaryStreamFactory = () => {
				cancel.Cancel ();
				return partial;
			};
			Assert.Catch<OperationCanceledException> (() => OpenPgpDocument.Scan (new MemoryStream (new byte[8192]), options, cancel.Token));
			Assert.That (partial.CanRead, Is.False);
		}

		[Test]
		public void TestSpillErrorsAsync ()
		{
			using var failure = new ThrowingWriteStream ();
			var options = new OpenPgpScanOptions { Storage = OpenPgpScanStorage.Buffered, MemoryThreshold = 4096, TemporaryStreamFactory = () => failure };
			Assert.ThrowsAsync<IOException> (() => OpenPgpDocument.ScanAsync (new MemoryStream (new byte[8192]), options));
			Assert.That (failure.IsDisposed, Is.True);
			using var temporary = new MemoryStream ();
			options.TemporaryStreamFactory = () => temporary;
			using var source = new ThrowingReadStream (new byte[8192], 5000);
			Assert.ThrowsAsync<IOException> (() => OpenPgpDocument.ScanAsync (source, options));
			Assert.That (source.IsDisposed, Is.False);
			Assert.That (temporary.CanRead, Is.False);

			using var cancel = new CancellationTokenSource ();
			using var partial = new MemoryStream ();
			options.TemporaryStreamFactory = () => {
				cancel.Cancel ();
				return partial;
			};
			Assert.CatchAsync<OperationCanceledException> (() => OpenPgpDocument.ScanAsync (new MemoryStream (new byte[8192]), options, cancel.Token));
			Assert.That (partial.CanRead, Is.False);
		}
	}
}
