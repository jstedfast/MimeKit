//
// ArgumentExceptionTests.cs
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

using System.Reflection;

using MimeKit;
using MimeKit.IO;
using MimeKit.Text;
using MimeKit.Tnef;
using MimeKit.Utils;
using MimeKit.Encodings;
using MimeKit.IO.Filters;
using MimeKit.Cryptography;

using UnitTests.IO;

namespace UnitTests {
	[TestFixture]
	public class ArgumentExceptionTests
	{
		[Test]
		public void TestOpenPgpScanArguments ()
		{
			var options = new OpenPgpScanOptions ();
			Assert.Throws<ArgumentOutOfRangeException> (() => options.Storage = (OpenPgpScanStorage) 3);
			Assert.Throws<ArgumentOutOfRangeException> (() => options.MemoryThreshold = 0);
			Assert.Throws<ArgumentOutOfRangeException> (() => options.MaxDecodedBytes = -1);
			Assert.Throws<ArgumentOutOfRangeException> (() => options.MaxBlocks = 0);
			Assert.Throws<ArgumentOutOfRangeException> (() => options.MaxOutputBytes = 0);
			Assert.Throws<ArgumentNullException> (() => MimePartExtensions.ScanOpenPgp (null));
			Assert.ThrowsAsync<ArgumentNullException> (() => MimePartExtensions.ScanOpenPgpAsync (null));
			using var part = new MimePart ();
			Assert.Throws<InvalidOperationException> (() => part.ScanOpenPgp ());
			Assert.ThrowsAsync<InvalidOperationException> (() => part.ScanOpenPgpAsync ());
			Assert.Throws<ArgumentNullException> (() => OpenPgpDocument.Scan (null));
			Assert.ThrowsAsync<ArgumentNullException> (() => OpenPgpDocument.ScanAsync (null));
			using var unreadable = new CanReadWriteSeekStream (false, true, false, false);
			Assert.Throws<ArgumentException> (() => OpenPgpDocument.Scan (unreadable));
			Assert.ThrowsAsync<ArgumentException> (() => OpenPgpDocument.ScanAsync (unreadable));
			using var document = OpenPgpDocument.Scan (Stream.Null);
			Assert.Throws<ArgumentOutOfRangeException> (() => _ = document[0]);
			Assert.Throws<ArgumentOutOfRangeException> (() => document.OpenRead (-1, 0));
			Assert.Throws<ArgumentOutOfRangeException> (() => document.OpenRead (1, 0));
			Assert.Throws<ArgumentOutOfRangeException> (() => document.OpenRead (0, -1));
			Assert.Throws<ArgumentOutOfRangeException> (() => document.OpenRead (0, long.MaxValue));
		}

		[Test]
		public void TestOpenPgpBlockArguments ()
		{
			using var ctx = new Cryptography.DummyOpenPgpContext (Path.Combine (Path.GetTempPath (), Guid.NewGuid ().ToString ()));
			using var input = new MemoryStream ("-----BEGIN PGP MESSAGE-----\n-----END PGP MESSAGE-----"u8.ToArray (), false);
			using var doc = OpenPgpDocument.Scan (input);
			var block = doc[0];
			Assert.Throws<ArgumentNullException> (() => block.VerifyTo (null, Stream.Null));
			Assert.Throws<ArgumentNullException> (() => block.VerifyTo (ctx, null));
			Assert.Throws<ArgumentException> (() => block.VerifyTo (ctx, input));
			Assert.Throws<ArgumentNullException> (() => block.DecryptTo (null, Stream.Null));
			Assert.Throws<ArgumentNullException> (() => block.DecryptTo (ctx, null));
			Assert.Throws<ArgumentException> (() => block.DecryptTo (ctx, input));
			Assert.ThrowsAsync<ArgumentNullException> (() => block.VerifyToAsync (null, Stream.Null));
			Assert.ThrowsAsync<ArgumentNullException> (() => block.VerifyToAsync (ctx, null));
			Assert.ThrowsAsync<ArgumentException> (() => block.VerifyToAsync (ctx, input));
			Assert.ThrowsAsync<ArgumentNullException> (() => block.DecryptToAsync (null, Stream.Null));
			Assert.ThrowsAsync<ArgumentNullException> (() => block.DecryptToAsync (ctx, null));
			Assert.ThrowsAsync<ArgumentException> (() => block.DecryptToAsync (ctx, input));
		}

		[Test]
		public void TestTryFindUrlDefaultSpan ()
		{
			Assert.That (TextUtils.TryFindUrl (default, out int index, out int length, out var href), Is.False);
			Assert.That (index, Is.Zero);
			Assert.That (length, Is.Zero);
			Assert.That (href, Is.Null);
		}

		[Test]
		public void TestAutocryptArguments ()
		{
			Assert.Throws<ArgumentNullException> (() => AutocryptKey.Export (null, "user", [1], default));
			Assert.Throws<ArgumentNullException> (() => new Autocrypt (null, [1]));
			Assert.Throws<ArgumentNullException> (() => new AutocryptGossip ("a@b", null));
			Assert.Throws<ArgumentException> (() => new Autocrypt ("a\r\nX: injected@b", [1]));
			Assert.Throws<ArgumentOutOfRangeException> (() => new Autocrypt ("a@b", [1], (AutocryptPreference) 2));
			Assert.Throws<ArgumentOutOfRangeException> (() => Autocrypt.Parse ([1], 0, -1));
			Assert.Throws<ArgumentNullException> (() => AutocryptGossip.Parse ((string) null));
			Assert.That (AutocryptGossip.TryParse ([1], -1, 1, out _), Is.False);
			Assert.Throws<ArgumentNullException> (() => new Autocrypt ("a@b", [1]).ToHeader (null));
			Assert.Throws<ArgumentNullException> (() => AutocryptExtensions.GetAutocryptObservation (null, default));

			using var message = new MimeMessage ();

			Assert.Throws<ArgumentNullException> (() => message.GetAutocryptGossip (null));
		}

		[Test]
		public void TestAutocryptPeerStateArguments ()
		{
			var state = new AutocryptPeerState ("a@b");
			var date = DateTimeOffset.UnixEpoch;

			Assert.Throws<ArgumentNullException> (() => new AutocryptPeerState (null));
			Assert.Throws<ArgumentException> (() => new AutocryptPeerState ("not a mailbox"));
			Assert.Throws<ArgumentException> (() => new AutocryptPeerState ("a@b", directTimestamp: date));
			Assert.Throws<ArgumentException> (() => new AutocryptPeerState ("a@b", gossipTimestamp: date));
			Assert.Throws<ArgumentException> (() => new AutocryptPeerState ("a@b", preference: AutocryptPreference.Mutual));
			Assert.Throws<ArgumentOutOfRangeException> (() => new AutocryptPeerState ("a@b", preference: (AutocryptPreference) 2));
			Assert.Throws<ArgumentException> (() => state.ApplyDirect (new AutocryptObservation ("c@d", date, null)));
			Assert.Throws<ArgumentNullException> (() => state.ApplyGossip (null, date));
			Assert.Throws<ArgumentException> (() => state.ApplyGossip (new AutocryptGossip ("c@d", [1]), date));
		}

		[Test]
		public void TestAutocryptSetupArguments ()
		{
			using var message = new MimeMessage ();
			var ring = Cryptography.AutocryptTests.SenderKeys.Value;
			var account = Cryptography.AutocryptTests.Bind (ring, DateTimeOffset.UtcNow.AddMinutes (1));
			var pass = "local".ToCharArray ();
			Assert.Throws<ArgumentNullException> (() => AutocryptSetupMessage.Create (null, pass, out _));
			Assert.Throws<ArgumentNullException> (() => AutocryptSetupMessage.Create (account, null, out _));
			Assert.Throws<ArgumentNullException> (() => AutocryptSetupMessage.Recover (null, account.Address, "code", pass));
			Assert.Throws<ArgumentNullException> (() => AutocryptSetupMessage.Recover (message, null, "code", pass));
			Assert.Throws<ArgumentException> (() => AutocryptSetupMessage.Recover (message, "not an address", "code", pass));
			Assert.Throws<ArgumentNullException> (() => AutocryptSetupMessage.Recover (message, account.Address, null, pass));
			Assert.Throws<ArgumentException> (() => AutocryptSetupMessage.Recover (message, account.Address, "", pass));
			Assert.Throws<ArgumentNullException> (() => AutocryptSetupMessage.Recover (message, account.Address, "code", null));
			Assert.Throws<ArgumentException> (() => AutocryptSetupMessage.Recover (message, account.Address, "code", []));
			Assert.Throws<ArgumentOutOfRangeException> (() => AutocryptSetupMessage.Recover (message, account.Address, "code", pass, 0));
			Assert.ThrowsAsync<ArgumentOutOfRangeException> (() => AutocryptSetupMessage.RecoverAsync (message, account.Address, "code", pass, 0));
		}

		[Test]
		public void TestAutocryptGenerateArguments ()
		{
			Assert.Throws<ArgumentNullException> (() => AutocryptAccount.Generate (null, default, ['x'], out _));
			Assert.Throws<ArgumentException> (() => AutocryptAccount.Generate ("not an address", default, ['x'], out _));
			Assert.Throws<ArgumentOutOfRangeException> (() => AutocryptAccount.Generate ("a@b", (AutocryptPreference) 2, ['x'], out _));
			Assert.Throws<ArgumentNullException> (() => AutocryptAccount.Generate ("a@b", default, null, out _));
			Assert.Throws<ArgumentException> (() => AutocryptAccount.Generate ("a@b", default, [], out _));
		}

		[Test]
		public void TestAutocryptAccountArguments ()
		{
			var ring = Cryptography.AutocryptTests.SenderKeys.Value;
			var time = DateTimeOffset.UtcNow.AddMinutes (1);
			var account = Cryptography.AutocryptTests.Bind (ring, time);
			var address = account.Address;
			var fingerprint = account.Key.EncryptionKey.GetFingerprint ();

			Assert.Throws<ArgumentNullException> (() => new AutocryptAccount (null, default, ring, address, fingerprint, time));
			Assert.Throws<ArgumentException> (() => new AutocryptAccount ("invalid", default, ring, address, fingerprint, time));
			Assert.Throws<ArgumentOutOfRangeException> (() => new AutocryptAccount (address, (AutocryptPreference) 2, ring, address, fingerprint, time));
			Assert.Throws<ArgumentNullException> (() => new AutocryptAccount (address, default, null, address, fingerprint, time));
			Assert.Throws<ArgumentNullException> (() => new AutocryptAccount (address, default, ring, null, fingerprint, time));
			Assert.Throws<ArgumentNullException> (() => new AutocryptAccount (address, default, ring, address, null, time));
			Assert.Throws<ArgumentException> (() => new AutocryptAccount (address, default, ring, address, account.Key.PrimaryKey.GetFingerprint (), time));
			Assert.Throws<ArgumentNullException> (() => account.Advertise (null, time));

			using var ctx = new Cryptography.DummyOpenPgpContext (Path.Combine (Path.GetTempPath (), Guid.NewGuid ().ToString ()));
			using var message = new MimeMessage ();
			var peers = new Dictionary<string, AutocryptPeerState> ();

			Assert.Throws<ArgumentNullException> (() => account.SignAndEncrypt (null, message, [], peers, time));
			Assert.Throws<ArgumentNullException> (() => account.SignAndEncrypt (ctx, null, [], peers, time));
			Assert.Throws<ArgumentNullException> (() => account.SignAndEncrypt (ctx, message, null, peers, time));
			Assert.Throws<ArgumentNullException> (() => account.SignAndEncrypt (ctx, message, [], null, time));
			Assert.ThrowsAsync<ArgumentNullException> (() => account.SignAndEncryptAsync (null, message, [], peers, time));
			Assert.ThrowsAsync<ArgumentNullException> (() => account.SignAndEncryptAsync (ctx, null, [], peers, time));
			Assert.ThrowsAsync<ArgumentNullException> (() => account.SignAndEncryptAsync (ctx, message, null, peers, time));
			Assert.ThrowsAsync<ArgumentNullException> (() => account.SignAndEncryptAsync (ctx, message, [], null, time));
		}

		[Test]
		public void TestAutocryptRecommendationArguments ()
		{
			var recipient = MailboxAddress.Parse ("alice@example.org");
			var peers = new Dictionary<string, AutocryptPeerState> { { recipient.Address, new AutocryptPeerState ("bob@example.org") } };

			Assert.Throws<ArgumentNullException> (() => AutocryptRecommendation.Evaluate (default, null, peers, default, false));
			Assert.Throws<ArgumentNullException> (() => AutocryptRecommendation.Evaluate (default, [], null, default, false));
			Assert.Throws<ArgumentOutOfRangeException> (() => AutocryptRecommendation.Evaluate ((AutocryptPreference) 2, [], peers, default, false));
			Assert.Throws<ArgumentException> (() => AutocryptRecommendation.Evaluate (default, [null], peers, default, false));
			Assert.Throws<ArgumentException> (() => AutocryptRecommendation.Evaluate (default, [recipient], peers, default, false));
		}

		[TestCase (-1)]
		[TestCase (2)]
		public void TestInvalidHtmlLimitExceededBehavior (int value)
		{
			var tokenizer = new HtmlTokenizer (TextReader.Null);
			var converter = new HtmlToHtml ();
			var rtf = new RtfToHtml ();

			Assert.Throws<ArgumentOutOfRangeException> (() => tokenizer.LimitExceededBehavior = (HtmlLimitExceededBehavior) value);
			Assert.Throws<ArgumentOutOfRangeException> (() => converter.LimitExceededBehavior = (HtmlLimitExceededBehavior) value);
			Assert.Throws<ArgumentOutOfRangeException> (() => rtf.LimitExceededBehavior = (HtmlLimitExceededBehavior) value);
		}

		[Test]
		public void TestRtfToHtmlNullHtmlComplianceOptions ()
		{
			var converter = new RtfToHtml ();
			Assert.Throws<ArgumentNullException> (() => converter.HtmlComplianceOptions = null);
		}

		[TestCase ("")]
		[TestCase (" text")]
		[TestCase ("text ")]
		[TestCase ("text/plain")]
		[TestCase ("plain; charset=utf-8")]
		[TestCase ("\"plain\"")]
		[TestCase ("pl\u00e4in")]
		[TestCase ("plain\r\nX-Injected: yes")]
		[TestCase ("\u0100")]
		public void TestContentTypeTokenArguments (string invalid)
		{
			var contentType = new ContentType ("text", "plain");
			int changed = 0;
			contentType.Changed += (sender, args) => changed++;

			Assert.That (Assert.Throws<ArgumentException> (() => new ContentType (invalid, "plain")).ParamName, Is.EqualTo ("mediaType"));
			Assert.That (Assert.Throws<ArgumentException> (() => new ContentType ("text", invalid)).ParamName, Is.EqualTo ("mediaSubtype"));
			Assert.That (Assert.Throws<ArgumentException> (() => contentType.MediaType = invalid).ParamName, Is.EqualTo ("value"));
			Assert.That (Assert.Throws<ArgumentException> (() => contentType.MediaSubtype = invalid).ParamName, Is.EqualTo ("value"));
			Assert.That (contentType.MimeType, Is.EqualTo ("text/plain"));
			Assert.That (changed, Is.Zero);
		}

		[Test]
		public void TestContentTypeNullArguments ()
		{
			Assert.That (Assert.Throws<ArgumentNullException> (() => new ContentType (null, "plain")).ParamName, Is.EqualTo ("mediaType"));
			Assert.That (Assert.Throws<ArgumentNullException> (() => new ContentType ("text", null)).ParamName, Is.EqualTo ("mediaSubtype"));
		}

		[TestCase ("")]
		[TestCase (" \t")]
		[TestCase (" example.com")]
		[TestCase ("example.com ")]
		[TestCase ("example..com")]
		[TestCase (".example.com")]
		[TestCase ("example.com.")]
		[TestCase ("@example.com")]
		[TestCase ("user@example.com")]
		[TestCase ("example.com,other.example")]
		[TestCase ("example.com:")]
		[TestCase ("example(comment).com")]
		[TestCase ("[127.0.0.1")]
		[TestCase ("[127.0.0.1]extra")]
		[TestCase ("[a\\b]")]
		[TestCase ("[a b]")]
		[TestCase ("[a[b]]")]
		[TestCase ("exam\u2008ple.com")]
		[TestCase ("example.com\r\nX-Injected: yes")]
		[TestCase ("a\0b")]
		[TestCase ("a\u007fb")]
		[TestCase ("a\u0085b")]
		public void TestDomainListSyntaxArguments (string invalid)
		{
			var list = new DomainList (new[] { "example.com" });
			int changed = 0;
			list.Changed += (sender, args) => changed++;

			Assert.That (Assert.Throws<ArgumentException> (() => new DomainList (new[] { "example.com", invalid })).ParamName, Is.EqualTo ("domains"));
			Assert.That (Assert.Throws<ArgumentException> (() => list.Add (invalid)).ParamName, Is.EqualTo ("domain"));
			Assert.That (Assert.Throws<ArgumentException> (() => list.Insert (0, invalid)).ParamName, Is.EqualTo ("domain"));
			Assert.That (Assert.Throws<ArgumentException> (() => list[0] = invalid).ParamName, Is.EqualTo ("value"));
			Assert.That (list.ToArray (), Is.EqualTo (new[] { "example.com" }));
			Assert.That (changed, Is.Zero);
			Assert.That (list.Contains (invalid), Is.False);
			Assert.That (list.IndexOf (invalid), Is.EqualTo (-1));
			Assert.That (list.Remove (invalid), Is.False);
		}

		[TestCase (0xd800)]
		[TestCase (0xdc00)]
		public void TestDomainListUnpairedSurrogate (int surrogate)
		{
			TestDomainListSyntaxArguments ("a" + (char) surrogate + "b");
		}

		[Test]
		public void TestDomainListNullElement ()
		{
			Assert.That (Assert.Throws<ArgumentException> (() => new DomainList (new string[] { "example.com", null })).ParamName, Is.EqualTo ("domains"));
		}

		[Test]
		public void TestMimeDecoderFlushArguments ()
		{
			var decoders = new IMimeDecoder[] { new Base64Decoder (), new QuotedPrintableDecoder (),
				new QuotedPrintableDecoder (true), new Rfc2231Decoder (), new UUDecoder (), new UUDecoder (true),
				new YEncDecoder (), new YEncDecoder (true), new PassThroughDecoder (ContentEncoding.Unspecified) };
			var input = new byte[4];
			var output = new byte[16];

			foreach (var decoder in decoders) {
				Assert.Throws<ArgumentNullException> (() => decoder.Flush (null, 0, 0, output));
				Assert.Throws<ArgumentNullException> (() => decoder.Flush (input, 0, input.Length, null));
				Assert.Throws<ArgumentOutOfRangeException> (() => decoder.Flush (input, -1, 0, output));
				Assert.Throws<ArgumentOutOfRangeException> (() => decoder.Flush (input, input.Length + 1, 0, output));
				Assert.Throws<ArgumentOutOfRangeException> (() => decoder.Flush (input, 0, -1, output));
				Assert.Throws<ArgumentOutOfRangeException> (() => decoder.Flush (input, 1, input.Length, output));
				Assert.Throws<ArgumentException> (() => decoder.Flush (input, 0, input.Length, Array.Empty<byte> ()));
			}
		}

		static IMimeParser CreateStorageParser (int overload, ParserOptions options, Stream stream, MimeContentStorage storage)
		{
			switch (overload) {
			case 0: return new MimeParser (stream, storage);
			case 1: return new MimeParser (stream, MimeFormat.Entity, storage);
			case 2: return new MimeParser (options, stream, storage);
			default: return new MimeParser (options, stream, MimeFormat.Entity, storage);
			}
		}

		[Test]
		public void TestContentStorageParserArguments ([Values (0, 1, 2, 3)] int overload)
		{
			using var memory = new MemoryStream ();
			using var nonseekable = new NonSeekableStream (memory);
			var options = ParserOptions.Default;
			var parser = CreateStorageParser (overload, options, memory, MimeContentStorage.Memory);

			foreach (var storage in new[] { (MimeContentStorage) (-1), (MimeContentStorage) 2, (MimeContentStorage) int.MaxValue }) {
				Assert.That (Assert.Throws<ArgumentOutOfRangeException> (() => CreateStorageParser (overload, options, memory, storage)).ParamName, Is.EqualTo ("storage"));
				Assert.That (Assert.Throws<ArgumentOutOfRangeException> (() => parser.SetStream (memory, storage)).ParamName, Is.EqualTo ("storage"));
				Assert.That (Assert.Throws<ArgumentOutOfRangeException> (() => parser.SetStream (memory, MimeFormat.Mbox, storage)).ParamName, Is.EqualTo ("storage"));
			}

			Assert.That (Assert.Throws<ArgumentException> (() => CreateStorageParser (overload, options, nonseekable, MimeContentStorage.Source)).ParamName, Is.EqualTo ("stream"));
			Assert.That (Assert.Throws<ArgumentException> (() => parser.SetStream (nonseekable, MimeContentStorage.Source)).ParamName, Is.EqualTo ("stream"));
			Assert.That (Assert.Throws<ArgumentException> (() => parser.SetStream (nonseekable, MimeFormat.Mbox, MimeContentStorage.Source)).ParamName, Is.EqualTo ("stream"));
			Assert.DoesNotThrow (() => CreateStorageParser (overload, options, nonseekable, MimeContentStorage.Memory));
			Assert.DoesNotThrow (() => parser.SetStream (nonseekable, MimeContentStorage.Memory));

			foreach (var storage in new[] { MimeContentStorage.Memory, MimeContentStorage.Source }) {
				Assert.Throws<ArgumentNullException> (() => CreateStorageParser (overload, options, null, storage));
				Assert.Throws<ArgumentNullException> (() => parser.SetStream (null, storage));
				Assert.Throws<ArgumentNullException> (() => parser.SetStream (null, MimeFormat.Mbox, storage));
				if (overload >= 2)
					Assert.Throws<ArgumentNullException> (() => CreateStorageParser (overload, null, memory, storage));
			}

			Assert.Throws<ArgumentOutOfRangeException> (() => parser.SetStream (memory, (MimeFormat) 255));
			Assert.Throws<ArgumentOutOfRangeException> (() => parser.SetStream (memory, (MimeFormat) 255, MimeContentStorage.Memory));
			Assert.Throws<ArgumentOutOfRangeException> (() => new MimeParser (memory, (MimeFormat) 255));
		}

		[Test]
		public void TestContentStorageLoadArguments ()
		{
			using var memory = new MemoryStream ();
			using var nonseekable = new NonSeekableStream (memory);
			var options = ParserOptions.Default;

			foreach (var storage in new[] { (MimeContentStorage) (-1), (MimeContentStorage) 2, (MimeContentStorage) int.MaxValue }) {
				Assert.Throws<ArgumentOutOfRangeException> (() => MimeMessage.Load (memory, storage));
				Assert.Throws<ArgumentOutOfRangeException> (() => MimeMessage.Load (options, memory, storage));
				Assert.Throws<ArgumentOutOfRangeException> (() => MimeEntity.Load (memory, storage));
				Assert.Throws<ArgumentOutOfRangeException> (() => MimeEntity.Load (options, memory, storage));
			}

			Assert.Throws<ArgumentException> (() => MimeMessage.Load (nonseekable, MimeContentStorage.Source));
			Assert.Throws<ArgumentException> (() => MimeMessage.Load (options, nonseekable, MimeContentStorage.Source));
			Assert.Throws<ArgumentException> (() => MimeEntity.Load (nonseekable, MimeContentStorage.Source));
			Assert.Throws<ArgumentException> (() => MimeEntity.Load (options, nonseekable, MimeContentStorage.Source));
		}

		[Test]
		public void TestContentStorageLoadArgumentsAsync ()
		{
			using var memory = new MemoryStream ();
			using var nonseekable = new NonSeekableStream (memory);
			var options = ParserOptions.Default;

			foreach (var storage in new[] { (MimeContentStorage) (-1), (MimeContentStorage) 2, (MimeContentStorage) int.MaxValue }) {
				Assert.ThrowsAsync<ArgumentOutOfRangeException> (async () => await MimeMessage.LoadAsync (memory, storage));
				Assert.ThrowsAsync<ArgumentOutOfRangeException> (async () => await MimeMessage.LoadAsync (options, memory, storage));
				Assert.ThrowsAsync<ArgumentOutOfRangeException> (async () => await MimeEntity.LoadAsync (memory, storage));
				Assert.ThrowsAsync<ArgumentOutOfRangeException> (async () => await MimeEntity.LoadAsync (options, memory, storage));
			}

			Assert.ThrowsAsync<ArgumentException> (async () => await MimeMessage.LoadAsync (nonseekable, MimeContentStorage.Source));
			Assert.ThrowsAsync<ArgumentException> (async () => await MimeMessage.LoadAsync (options, nonseekable, MimeContentStorage.Source));
			Assert.ThrowsAsync<ArgumentException> (async () => await MimeEntity.LoadAsync (nonseekable, MimeContentStorage.Source));
			Assert.ThrowsAsync<ArgumentException> (async () => await MimeEntity.LoadAsync (options, nonseekable, MimeContentStorage.Source));
		}

		[Test]
		public void TestEnrichedToHtmlArguments ()
		{
			var converter = new EnrichedToHtml ();
			using var reader = new StringReader ("");
			using var writer = new StringWriter ();

			foreach (int value in new[] { 0, -1 }) {
				Assert.Throws<ArgumentOutOfRangeException> (() => converter.MaxElementDepth = value);
				Assert.Throws<ArgumentOutOfRangeException> (() => converter.MaxParameterLength = value);
				Assert.Throws<ArgumentOutOfRangeException> (() => converter.MaxInputLength = value);
				Assert.Throws<ArgumentOutOfRangeException> (() => converter.MaxOutputLength = value);
			}
			Assert.Throws<ArgumentNullException> (() => converter.InputEncoding = null);
			Assert.Throws<ArgumentNullException> (() => converter.OutputEncoding = null);
			Assert.Throws<ArgumentOutOfRangeException> (() => converter.InputStreamBufferSize = 0);
			Assert.Throws<ArgumentOutOfRangeException> (() => converter.OutputStreamBufferSize = 0);
			Assert.Throws<ArgumentNullException> (() => converter.Convert (null));
			Assert.Throws<ArgumentNullException> (() => converter.Convert ((Stream) null, Stream.Null));
			Assert.Throws<ArgumentNullException> (() => converter.Convert (Stream.Null, (Stream) null));
			Assert.Throws<ArgumentNullException> (() => converter.Convert ((TextReader) null, Stream.Null));
			Assert.Throws<ArgumentNullException> (() => converter.Convert (reader, (Stream) null));
			Assert.Throws<ArgumentNullException> (() => converter.Convert ((Stream) null, writer));
			Assert.Throws<ArgumentNullException> (() => converter.Convert (Stream.Null, (TextWriter) null));
			Assert.Throws<ArgumentNullException> (() => converter.Convert ((TextReader) null, writer));
			Assert.Throws<ArgumentNullException> (() => converter.Convert (reader, (TextWriter) null));
		}

		[Test]
		public void TestHtmlToMarkdownArguments ()
		{
			var converter = new HtmlToMarkdown ();
			Assert.Throws<ArgumentNullException> (() => converter.Convert ((TextReader) null, TextWriter.Null));
			Assert.Throws<ArgumentNullException> (() => converter.Convert (TextReader.Null, (TextWriter) null));
			Assert.Throws<ArgumentOutOfRangeException> (() => converter.MaxElementDepth = 0);
			Assert.Throws<ArgumentOutOfRangeException> (() => converter.MaxInputLength = 0);
			Assert.Throws<ArgumentOutOfRangeException> (() => converter.MaxOutputLength = 0);
			Assert.Throws<ArgumentOutOfRangeException> (() => converter.MaxLineLength = -1);
			Assert.Throws<ArgumentOutOfRangeException> (() => converter.ImageMode = (MarkdownImageMode) 3);
			Assert.Throws<ArgumentOutOfRangeException> (() => converter.HardBreak = (MarkdownHardBreak) (-1));
		}

		[Test]
		public void TestHtmlToTextArguments ()
		{
			var converter = new HtmlToText ();
			using var reader = new StringReader ("");
			using var writer = new StringWriter ();

			Assert.Throws<ArgumentOutOfRangeException> (() => converter.MaxElementDepth = 0);
			Assert.Throws<ArgumentOutOfRangeException> (() => converter.MaxElementDepth = -1);
			Assert.Throws<ArgumentOutOfRangeException> (() => converter.MaxInputLength = 0);
			Assert.Throws<ArgumentOutOfRangeException> (() => converter.MaxInputLength = -1);
			Assert.Throws<ArgumentOutOfRangeException> (() => converter.MaxOutputLength = 0);
			Assert.Throws<ArgumentOutOfRangeException> (() => converter.MaxOutputLength = -1);
			Assert.Throws<ArgumentNullException> (() => converter.InputEncoding = null);
			Assert.Throws<ArgumentNullException> (() => converter.OutputEncoding = null);
			Assert.Throws<ArgumentOutOfRangeException> (() => converter.InputStreamBufferSize = 0);
			Assert.Throws<ArgumentOutOfRangeException> (() => converter.OutputStreamBufferSize = 0);
			Assert.Throws<ArgumentNullException> (() => converter.Convert (null));
			Assert.Throws<ArgumentNullException> (() => converter.Convert ((Stream) null, Stream.Null));
			Assert.Throws<ArgumentNullException> (() => converter.Convert (Stream.Null, (Stream) null));
			Assert.Throws<ArgumentNullException> (() => converter.Convert ((TextReader) null, Stream.Null));
			Assert.Throws<ArgumentNullException> (() => converter.Convert (reader, (Stream) null));
			Assert.Throws<ArgumentNullException> (() => converter.Convert ((Stream) null, writer));
			Assert.Throws<ArgumentNullException> (() => converter.Convert (Stream.Null, (TextWriter) null));
			Assert.Throws<ArgumentNullException> (() => converter.Convert ((TextReader) null, writer));
			Assert.Throws<ArgumentNullException> (() => converter.Convert (reader, (TextWriter) null));
		}

		[Test]
		public void TestYEncOptionsArguments ()
		{
			var options = new YEncOptions ();
			Assert.That (options.MaxLineLength, Is.EqualTo (16384));
			Assert.That (options.MaxDecodedSize, Is.EqualTo (1024L * 1024 * 1024));
			Assert.That (options.NewLineFormat, Is.EqualTo (NewLineFormat.Dos));
			Assert.That (options.FileNameEncoding.CodePage, Is.EqualTo (28591));
			Assert.Throws<ArgumentNullException> (() => options.FileNameEncoding = null);
			Assert.Throws<ArgumentOutOfRangeException> (() => options.MaxLineLength = 0);
			Assert.Throws<ArgumentOutOfRangeException> (() => options.MaxLineLength = int.MaxValue - 1);
			Assert.Throws<ArgumentOutOfRangeException> (() => options.MaxDecodedSize = -1);
			Assert.Throws<ArgumentOutOfRangeException> (() => options.NewLineFormat = NewLineFormat.Mixed);
			Assert.Throws<ArgumentOutOfRangeException> (() => options.NewLineFormat = (NewLineFormat) 255);
		}

		[Test]
		public void TestYEncHeaderArguments ()
		{
			Assert.Throws<ArgumentNullException> (() => new YEncHeader (null, 0));
			foreach (var name in new[] { "", " x", "x ", "x\0y", "x\ny", "x\ry" })
				Assert.Throws<ArgumentException> (() => new YEncHeader (name, 0));
			Assert.Throws<ArgumentOutOfRangeException> (() => new YEncHeader ("x", -1));
			Assert.Throws<ArgumentOutOfRangeException> (() => new YEncHeader ("x", 0, lineLength: 0));
			Assert.Throws<ArgumentOutOfRangeException> (() => new YEncHeader ("x", 0, lineLength: int.MaxValue - 1));
			Assert.Throws<ArgumentOutOfRangeException> (() => new YEncHeader ("x", 0, partNumber: -1));
			Assert.Throws<ArgumentOutOfRangeException> (() => new YEncHeader ("x", 0, totalParts: -1));
			Assert.Throws<ArgumentOutOfRangeException> (() => new YEncHeader ("x", 0, totalParts: 1));
			Assert.Throws<ArgumentOutOfRangeException> (() => new YEncHeader ("x", 1, partNumber: 2, totalParts: 1, begin: 1, end: 1));
			Assert.Throws<ArgumentOutOfRangeException> (() => new YEncHeader ("x", 1, begin: 1));
			Assert.Throws<ArgumentOutOfRangeException> (() => new YEncHeader ("x", 1, end: 1));
			Assert.Throws<ArgumentOutOfRangeException> (() => new YEncHeader ("x", 1, partNumber: 1, begin: 0, end: 1));
			Assert.Throws<ArgumentOutOfRangeException> (() => new YEncHeader ("x", 1, partNumber: 1, begin: 2, end: 2));
			Assert.Throws<ArgumentOutOfRangeException> (() => new YEncHeader ("x", 2, partNumber: 1, begin: 2, end: 1));
			Assert.Throws<ArgumentOutOfRangeException> (() => new YEncHeader ("x", 1, partNumber: 1, begin: 1, end: 2));
			Assert.That (new YEncHeader ("x", long.MaxValue, partNumber: 1, begin: 1, end: long.MaxValue).DecodedSize, Is.EqualTo (long.MaxValue));
		}

		[Test]
		public void TestYEncReaderArguments ()
		{
			using var closed = new MemoryStream ();
			closed.Dispose ();
			Assert.Throws<ArgumentNullException> (() => new YEncReader (null));
			Assert.Throws<ArgumentException> (() => new YEncReader (closed));
			using var input = new MemoryStream ();
			using var readOnly = new MemoryStream (Array.Empty<byte> (), false);
			using var reader = new YEncReader (input);
			Assert.Throws<ArgumentNullException> (() => reader.DecodeTo (null));
			Assert.Throws<ArgumentException> (() => reader.DecodeTo (readOnly));
			Assert.Throws<ArgumentException> (() => reader.DecodeTo (input));
		}

		[Test]
		public void TestYEncReaderArgumentsAsync ()
		{
			using var input = new MemoryStream ();
			using var readOnly = new MemoryStream (Array.Empty<byte> (), false);
			using var reader = new YEncReader (input);
			Assert.ThrowsAsync<ArgumentNullException> (() => reader.DecodeToAsync (null));
			Assert.ThrowsAsync<ArgumentException> (() => reader.DecodeToAsync (readOnly));
			Assert.ThrowsAsync<ArgumentException> (() => reader.DecodeToAsync (input));
		}

		[Test]
		public void TestYEncWriterArguments ()
		{
			using var closed = new MemoryStream ();
			closed.Dispose ();
			using var readOnly = new MemoryStream (Array.Empty<byte> (), false);
			Assert.Throws<ArgumentNullException> (() => new YEncWriter (null));
			Assert.Throws<ArgumentException> (() => new YEncWriter (readOnly));
			using var output = new MemoryStream ();
			using var writer = new YEncWriter (output, new YEncOptions { MaxLineLength = 128, MaxDecodedSize = 9 });
			var header = new YEncHeader ("x", 0, 60);
			Assert.Throws<ArgumentNullException> (() => writer.Write (null, readOnly));
			Assert.Throws<ArgumentNullException> (() => writer.Write (header, null));
			Assert.Throws<ArgumentException> (() => writer.Write (header, closed));
			Assert.Throws<ArgumentException> (() => writer.Write (header, output));
			foreach (int width in new[] { 59, 999, 128 })
				Assert.Throws<ArgumentOutOfRangeException> (() => writer.Write (new YEncHeader ("x", 0, width), readOnly));
			Assert.Throws<ArgumentOutOfRangeException> (() => writer.Write (new YEncHeader ("x", 10, 60), readOnly));
			Assert.Throws<ArgumentException> (() => writer.Write (new YEncHeader (new string ('x', 128), 0, 60), readOnly));
			Assert.Throws<System.Text.EncoderFallbackException> (() => writer.Write (new YEncHeader ("\u65e5", 0, 60), readOnly));
			Assert.That (output.Length, Is.Zero);
			Assert.That (writer.Write (header, readOnly), Is.Zero);
		}

		[Test]
		public async Task TestYEncWriterArgumentsAsync ()
		{
			using var closed = new MemoryStream ();
			closed.Dispose ();
			using var input = new MemoryStream ();
			using var output = new MemoryStream ();
			using var writer = new YEncWriter (output, new YEncOptions { MaxLineLength = 128, MaxDecodedSize = 9 });
			var header = new YEncHeader ("x", 0, 60);
			Assert.ThrowsAsync<ArgumentNullException> (() => writer.WriteAsync (null, input));
			Assert.ThrowsAsync<ArgumentNullException> (() => writer.WriteAsync (header, null));
			Assert.ThrowsAsync<ArgumentException> (() => writer.WriteAsync (header, closed));
			Assert.ThrowsAsync<ArgumentException> (() => writer.WriteAsync (header, output));
			foreach (int width in new[] { 59, 999, 128 })
				Assert.ThrowsAsync<ArgumentOutOfRangeException> (() => writer.WriteAsync (new YEncHeader ("x", 0, width), input));
			Assert.ThrowsAsync<ArgumentOutOfRangeException> (() => writer.WriteAsync (new YEncHeader ("x", 10, 60), input));
			Assert.ThrowsAsync<ArgumentException> (() => writer.WriteAsync (new YEncHeader (new string ('x', 128), 0, 60), input));
			Assert.ThrowsAsync<System.Text.EncoderFallbackException> (() => writer.WriteAsync (new YEncHeader ("\u65e5", 0, 60), input));
			Assert.That (output.Length, Is.Zero);
			Assert.That (await writer.WriteAsync (header, input), Is.Zero);
		}

		[Test]
		public void TestTnefWriterTemporaryStreamFactoryArguments ()
		{
			using var output = new MemoryStream ();
			using var writer = new TnefWriter (output);

			var exception = Assert.Throws<ArgumentNullException> (() => writer.TemporaryStreamFactory = null);
			Assert.That (exception.ParamName, Is.EqualTo ("value"));
		}

		[Test]
		public void TestTemporarySecureMimeContextTrustArguments ()
		{
			using var ctx = new TemporarySecureMimeContext ();
			Assert.Throws<ArgumentNullException> (() => ctx.Import ((Org.BouncyCastle.X509.X509Certificate) null, true));
			Assert.ThrowsAsync<ArgumentNullException> (() => ctx.ImportAsync ((Org.BouncyCastle.X509.X509Certificate) null, true));
			using var canceled = new CancellationTokenSource ();
			canceled.Cancel ();
			var root = Cryptography.SecureMimeTestsBase.RootCertificate;
			Assert.Throws<OperationCanceledException> (() => ctx.Import (root, true, canceled.Token));
			Assert.ThrowsAsync<OperationCanceledException> (() => ctx.ImportAsync (root, true, canceled.Token));
		}

		[Test]
		public void TestMaxDecompressedSizeArguments ()
		{
			using var ctx = new TemporarySecureMimeContext ();
			Assert.Throws<ArgumentOutOfRangeException> (() => ctx.MaxDecompressedSize = 0);
			Assert.Throws<ArgumentOutOfRangeException> (() => ctx.MaxDecompressedSize = -1);
		}

		static void AssertFilterArguments (IMimeFilter filter)
		{
			int outputIndex, outputLength;
			var input = new byte[1024];
			ArgumentException ex;

			// Filter
			Assert.Throws<ArgumentNullException> (() => filter.Filter (null, 0, 0, out outputIndex, out outputLength),
				"{0}.Filter did not throw ArgumentNullException when input was null.", filter.GetType ().Name);

			ex = Assert.Throws<ArgumentOutOfRangeException> (() => filter.Filter (input, -1, 0, out outputIndex, out outputLength),
				"{0}.Filter did not throw ArgumentOutOfRangeException when startIndex was -1.", filter.GetType ().Name);
			Assert.That (ex.ParamName, Is.EqualTo ("startIndex"));

			ex = Assert.Throws<ArgumentOutOfRangeException> (() => filter.Filter (input, 0, -1, out outputIndex, out outputLength),
				"{0}.Filter did not throw ArgumentOutOfRangeException when length was -1.", filter.GetType ().Name);
			Assert.That (ex.ParamName, Is.EqualTo ("length"));

			ex = Assert.Throws<ArgumentOutOfRangeException> (() => filter.Filter (input, 1025, 0, out outputIndex, out outputLength),
				"{0}.Filter did not throw ArgumentOutOfRangeException when startIndex was > 1024.", filter.GetType ().Name);
			Assert.That (ex.ParamName, Is.EqualTo ("startIndex"));

			ex = Assert.Throws<ArgumentOutOfRangeException> (() => filter.Filter (input, 0, 1025, out outputIndex, out outputLength),
				"{0}.Filter did not throw ArgumentOutOfRangeException when length was > 1024.", filter.GetType ().Name);
			Assert.That (ex.ParamName, Is.EqualTo ("length"));

			// Flush
			Assert.Throws<ArgumentNullException> (() => filter.Flush (null, 0, 0, out outputIndex, out outputLength),
				"{0}.Filter did not throw ArgumentNullException when input was null.", filter.GetType ().Name);

			ex = Assert.Throws<ArgumentOutOfRangeException> (() => filter.Flush (input, -1, 0, out outputIndex, out outputLength),
				"{0}.Filter did not throw ArgumentOutOfRangeException when startIndex was -1.", filter.GetType ().Name);
			Assert.That (ex.ParamName, Is.EqualTo ("startIndex"));

			ex = Assert.Throws<ArgumentOutOfRangeException> (() => filter.Flush (input, 0, -1, out outputIndex, out outputLength),
				"{0}.Filter did not throw ArgumentOutOfRangeException when length was -1.", filter.GetType ().Name);
			Assert.That (ex.ParamName, Is.EqualTo ("length"));

			ex = Assert.Throws<ArgumentOutOfRangeException> (() => filter.Flush (input, 1025, 0, out outputIndex, out outputLength),
				"{0}.Filter did not throw ArgumentOutOfRangeException when startIndex was > 1024.", filter.GetType ().Name);
			Assert.That (ex.ParamName, Is.EqualTo ("startIndex"));

			ex = Assert.Throws<ArgumentOutOfRangeException> (() => filter.Flush (input, 0, 1025, out outputIndex, out outputLength),
				"{0}.Filter did not throw ArgumentOutOfRangeException when length was > 1024.", filter.GetType ().Name);
			Assert.That (ex.ParamName, Is.EqualTo ("length"));

			filter.Reset ();
		}

		[Test]
		public void TestEncoderNewLineFormatArguments ()
		{
			foreach (var format in new[] { NewLineFormat.Mixed, (NewLineFormat) 255, (NewLineFormat) 99 }) {
				Assert.Throws<ArgumentOutOfRangeException> (() => new Base64Encoder (format));
				Assert.Throws<ArgumentOutOfRangeException> (() => new QuotedPrintableEncoder (format));
				Assert.Throws<ArgumentOutOfRangeException> (() => new UUEncoder (format));
				Assert.Throws<ArgumentOutOfRangeException> (() => new YEncEncoder (format));
				Assert.Throws<ArgumentOutOfRangeException> (() => EncoderFilter.Create (ContentEncoding.Base64, format));
				Assert.Throws<ArgumentOutOfRangeException> (() => EncoderFilter.Create ("base64", format));
				Assert.Throws<ArgumentOutOfRangeException> (() => EncoderFilter.Create (ContentEncoding.Binary, format));
				Assert.Throws<ArgumentOutOfRangeException> (() => EncoderFilter.Create ("unknown", format));
			}

			foreach (var format in new[] { NewLineFormat.Dos, NewLineFormat.Unix }) {
				Assert.Throws<ArgumentNullException> (() => EncoderFilter.Create (null, format));
				foreach (int maxLineLength in new[] { 59, 999 }) {
					Assert.Throws<ArgumentOutOfRangeException> (() => new Base64Encoder (format, maxLineLength));
					Assert.Throws<ArgumentOutOfRangeException> (() => new QuotedPrintableEncoder (format, maxLineLength));
					Assert.Throws<ArgumentOutOfRangeException> (() => new YEncEncoder (format, maxLineLength));
					Assert.Throws<ArgumentOutOfRangeException> (() => EncoderFilter.Create (ContentEncoding.Base64, format, maxLineLength));
					Assert.Throws<ArgumentOutOfRangeException> (() => EncoderFilter.Create ("quoted-printable", format, maxLineLength));
				}
			}
		}

		[Test]
		public void TestFilterArguments ()
		{
			Assert.Throws<ArgumentNullException> (() => new EncoderFilter (null));
			Assert.Throws<ArgumentNullException> (() => new DecoderFilter (null));

			AssertFilterArguments (new Dos2UnixFilter ());
			AssertFilterArguments (new Unix2DosFilter ());
			AssertFilterArguments (new MboxFromFilter ());
			AssertFilterArguments (new ArmoredFromFilter ());
			AssertFilterArguments (new BestEncodingFilter ());
			AssertFilterArguments (new CharsetFilter ("iso-8859-1", "utf-8"));
			AssertFilterArguments (DecoderFilter.Create (ContentEncoding.Base64));
			AssertFilterArguments (EncoderFilter.Create (ContentEncoding.Base64));
			AssertFilterArguments (DecoderFilter.Create (ContentEncoding.QuotedPrintable));
			AssertFilterArguments (EncoderFilter.Create (ContentEncoding.QuotedPrintable));
			AssertFilterArguments (DecoderFilter.Create (ContentEncoding.UUEncode));
			AssertFilterArguments (EncoderFilter.Create (ContentEncoding.UUEncode));
			AssertFilterArguments (new TrailingWhitespaceFilter ());
			AssertFilterArguments (new DkimRelaxedBodyFilter ());
			AssertFilterArguments (new DkimSimpleBodyFilter ());
		}

		static void AssertParseArguments (Type type)
		{
			const string text = "this is a dummy text buffer";
			var options = ParserOptions.Default;
			var buffer = new byte[1024];

			foreach (var method in type.GetMethods (BindingFlags.Public | BindingFlags.Static)) {
				if (method.Name != "Parse")
					continue;

				var parameters = method.GetParameters ();
				var args = new object[parameters.Length];
				TargetInvocationException tie;
				ArgumentException ex;
				int bufferIndex = 0;
				int idx = 0;
				int length;

				if (parameters[idx].ParameterType == typeof (ParserOptions))
					args[idx++] = null;

				// this is either a byte[] or string buffer
				bufferIndex = idx;
				if (parameters[idx].ParameterType == typeof (byte[])) {
					length = buffer.Length;
					args[idx++] = buffer;
				} else {
					length = text.Length;
					args[idx++] = text;
				}

				if (idx < parameters.Length && parameters[idx].ParameterType == typeof (int)) {
					// startIndex
					args[idx++] = 0;
				}

				if (idx < parameters.Length && parameters[idx].ParameterType == typeof (int)) {
					// length
					args[idx++] = length;
				}

				if (bufferIndex == 1) {
					tie = Assert.Throws<TargetInvocationException> (() => method.Invoke (null, args),
						"{0}.{1} did not throw an exception when options was null.", type.Name, method.Name);
					Assert.That (tie.InnerException, Is.InstanceOf<ArgumentNullException> ());
					ex = (ArgumentException) tie.InnerException;
					Assert.That (ex.ParamName, Is.EqualTo ("options"));

					args[0] = options;
				}

				var buf = args[bufferIndex];
				args[bufferIndex] = null;
				tie = Assert.Throws<TargetInvocationException> (() => method.Invoke (null, args),
					"{0}.{1} did not throw an exception when {2} was null.", type.Name, method.Name, parameters[bufferIndex].Name);
				Assert.That (tie.InnerException, Is.InstanceOf<ArgumentNullException> ());
				ex = (ArgumentException) tie.InnerException;
				Assert.That (ex.ParamName, Is.EqualTo (parameters[bufferIndex].Name));
				args[bufferIndex] = buf;

				idx = bufferIndex + 1;
				if (idx < parameters.Length && parameters[idx].ParameterType == typeof (int)) {
					// startIndex
					args[idx] = -1;

					tie = Assert.Throws<TargetInvocationException> (() => method.Invoke (null, args),
						"{0}.{1} did not throw ArgumentOutOfRangeException when {2} was -1.", type.Name, method.Name, parameters[idx].Name);
					Assert.That (tie.InnerException, Is.InstanceOf<ArgumentOutOfRangeException> ());
					ex = (ArgumentException) tie.InnerException;
					Assert.That (ex.ParamName, Is.EqualTo (parameters[idx].Name));

					args[idx] = length + 1;

					tie = Assert.Throws<TargetInvocationException> (() => method.Invoke (null, args),
						"{0}.{1} did not throw an exception when {2} was > length.", type.Name, method.Name, parameters[idx].Name);
					Assert.That(tie.InnerException, Is.InstanceOf<ArgumentOutOfRangeException>());
					ex = (ArgumentException) tie.InnerException;
					Assert.That (ex.ParamName, Is.EqualTo (parameters[idx].Name));

					args[idx++] = 0;
				}

				if (idx < parameters.Length && parameters[idx].ParameterType == typeof (int)) {
					// length
					args[idx] = -1;

					tie = Assert.Throws<TargetInvocationException> (() => method.Invoke (null, args),
						"{0}.{1} did not throw an exception when {2} was -1.", type.Name, method.Name, parameters[idx].Name);
					Assert.That(tie.InnerException, Is.InstanceOf<ArgumentOutOfRangeException>());
					ex = (ArgumentException) tie.InnerException;
					Assert.That (ex.ParamName, Is.EqualTo (parameters[idx].Name));

					args[idx] = length + 1;

					tie = Assert.Throws<TargetInvocationException> (() => method.Invoke (null, args),
						"{0}.{1} did not throw an exception when {2} was > length.", type.Name, method.Name, parameters[idx].Name);
					Assert.That(tie.InnerException, Is.InstanceOf<ArgumentOutOfRangeException>());
					ex = (ArgumentException) tie.InnerException;
					Assert.That (ex.ParamName, Is.EqualTo (parameters[idx].Name));

					idx++;
				}
			}
		}

		[Test]
		public void TestParseArguments ()
		{
			AssertParseArguments (typeof (GroupAddress));
			AssertParseArguments (typeof (MailboxAddress));
			AssertParseArguments (typeof (InternetAddress));
			AssertParseArguments (typeof (InternetAddressList));

			AssertParseArguments (typeof (ContentDisposition));
			AssertParseArguments (typeof (ContentType));
			AssertParseArguments (typeof (DomainList));
			AssertParseArguments (typeof (Header));

			AssertParseArguments (typeof (DateUtils));
			AssertParseArguments (typeof (MimeUtils));

			AssertParseArguments (typeof (DmarcRecord));
		}

		static void AssertTryParseArguments (Type type)
		{
			const string text = "this is a dummy text buffer";
			var options = ParserOptions.Default;
			var buffer = new byte[1024];

			foreach (var method in type.GetMethods (BindingFlags.Public | BindingFlags.Static)) {
				if (method.Name != "TryParse")
					continue;

				var parameters = method.GetParameters ();
				var args = new object[parameters.Length];
				int bufferIndex = 0;
				bool retval;
				int idx = 0;
				int length;

				if (parameters[idx].ParameterType == typeof (ParserOptions))
					args[idx++] = null;

				// this is either a byte[] or string buffer
				bufferIndex = idx;
				if (parameters[idx].ParameterType == typeof (byte[])) {
					length = buffer.Length;
					args[idx++] = buffer;
				} else {
					length = text.Length;
					args[idx++] = text;
				}

				if (idx < parameters.Length && parameters[idx].ParameterType == typeof (int)) {
					// startIndex
					args[idx++] = 0;
				}

				if (idx < parameters.Length && parameters[idx].ParameterType == typeof (int)) {
					// length
					args[idx++] = length;
				}

				if (bufferIndex == 1) {
					retval = (bool) method.Invoke (null, args);
					Assert.That (retval, Is.False, $"{type.Name}.{method.Name} did not return false when options was null.");
					args[0] = options;
				}

				var buf = args[bufferIndex];
				args[bufferIndex] = null;
				retval = (bool) method.Invoke (null, args);
				Assert.That (retval, Is.False, $"{type.Name}.{method.Name} did not return false when {parameters[bufferIndex].Name} was null.");
				args[bufferIndex] = buf;

				idx = bufferIndex + 1;
				if (idx < parameters.Length && parameters[idx].ParameterType == typeof (int)) {
					// startIndex
					args[idx] = -1;

					retval = (bool) method.Invoke (null, args);
					Assert.That (retval, Is.False, $"{type.Name}.{method.Name} did not return false when {parameters[idx].Name} was -1.");

					args[idx] = length + 1;

					retval = (bool) method.Invoke (null, args);
					Assert.That (retval, Is.False, $"{type.Name}.{method.Name} did not return false when {parameters[idx].Name} was > length.");

					args[idx++] = 0;
				}

				if (idx < parameters.Length && parameters[idx].ParameterType == typeof (int)) {
					// length
					args[idx] = -1;

					retval = (bool) method.Invoke (null, args);
					Assert.That (retval, Is.False, $"{type.Name}.{method.Name} did not return false when {parameters[idx].Name} was -1.");

					args[idx] = length + 1;

					retval = (bool) method.Invoke (null, args);
					Assert.That (retval, Is.False, $"{type.Name}.{method.Name} did not return false when {parameters[idx].Name} was > length.");

					idx++;
				}
			}
		}

		[Test]
		public void TestTryParseArguments ()
		{
			AssertTryParseArguments (typeof (GroupAddress));
			AssertTryParseArguments (typeof (MailboxAddress));
			AssertTryParseArguments (typeof (InternetAddress));
			AssertTryParseArguments (typeof (InternetAddressList));

			AssertTryParseArguments (typeof (ContentDisposition));
			AssertTryParseArguments (typeof (ContentType));
			AssertTryParseArguments (typeof (DomainList));
			AssertTryParseArguments (typeof (Header));

			AssertTryParseArguments (typeof (DateUtils));
			AssertTryParseArguments (typeof (MimeUtils));

			AssertTryParseArguments (typeof (DmarcRecord));
		}

		[Test]
		public void TestBufferPoolArguments ()
		{
			Assert.Throws<ArgumentOutOfRangeException> (() => new BufferPool (-1, 16));
			Assert.Throws<ArgumentOutOfRangeException> (() => new BufferPool (1024, -1));

			var pool = new BufferPool (16, 2);
			Assert.Throws<ArgumentNullException> (() => pool.Return (null));
			Assert.Throws<ArgumentException> (() => pool.Return (new byte[8]));
		}

		static void AssertStreamArguments (Stream stream)
		{
			var buffer = new byte[1024];
			ArgumentException ex;

			if (stream.CanRead) {
				ex = Assert.Throws<ArgumentNullException> (() => stream.Read (null, 0, 0),
					"{0}.Read() does not throw an ArgumentNullException when buffer is null.", stream.GetType ().Name);
				Assert.That (ex.ParamName, Is.EqualTo ("buffer"));

				ex = Assert.Throws<ArgumentOutOfRangeException> (() => stream.Read (buffer, -1, 0),
					"{0}.Read() does not throw an ArgumentOutOfRangeException when offset is -1.", stream.GetType ().Name);
				Assert.That (ex.ParamName, Is.EqualTo ("offset"));

				ex = Assert.Throws<ArgumentOutOfRangeException> (() => stream.Read (buffer, buffer.Length + 1, 0),
					"{0}.Read() does not throw an ArgumentOutOfRangeException when offset > buffer length.", stream.GetType ().Name);
				Assert.That (ex.ParamName, Is.EqualTo ("offset"));

				ex = Assert.Throws<ArgumentOutOfRangeException> (() => stream.Read (buffer, 0, -1),
					"{0}.Read() does not throw an ArgumentOutOfRangeException when count is -1.", stream.GetType ().Name);
				Assert.That (ex.ParamName, Is.EqualTo ("count"));

				ex = Assert.Throws<ArgumentOutOfRangeException> (() => stream.Read (buffer, 0, buffer.Length + 1),
					"{0}.Read() does not throw an ArgumentOutOfRangeException when count > buffer length.", stream.GetType ().Name);
				Assert.That (ex.ParamName, Is.EqualTo ("count"));

				ex = Assert.ThrowsAsync<ArgumentNullException> (async () => await stream.ReadAsync (null, 0, 0),
					"{0}.ReadAsync() does not throw an ArgumentNullException when buffer is null.", stream.GetType ().Name);
				Assert.That (ex.ParamName, Is.EqualTo ("buffer"));

				ex = Assert.ThrowsAsync<ArgumentOutOfRangeException> (async () => await stream.ReadAsync (buffer, -1, 0),
					"{0}.ReadAsync() does not throw an ArgumentOutOfRangeException when offset is -1.", stream.GetType ().Name);
				Assert.That (ex.ParamName, Is.EqualTo ("offset"));

				ex = Assert.ThrowsAsync<ArgumentOutOfRangeException> (async () => await stream.ReadAsync (buffer, buffer.Length + 1, 0),
					"{0}.ReadAsync() does not throw an ArgumentOutOfRangeException when offset > buffer length.", stream.GetType ().Name);
				Assert.That (ex.ParamName, Is.EqualTo ("offset"));

				ex = Assert.ThrowsAsync<ArgumentOutOfRangeException> (async () => await stream.ReadAsync (buffer, 0, -1),
					"{0}.ReadAsync() does not throw an ArgumentOutOfRangeException when count is -1.", stream.GetType ().Name);
				Assert.That (ex.ParamName, Is.EqualTo ("count"));

				ex = Assert.ThrowsAsync<ArgumentOutOfRangeException> (async () => await stream.ReadAsync (buffer, 0, buffer.Length + 1),
					"{0}.ReadAsync() does not throw an ArgumentOutOfRangeException when count > buffer length.", stream.GetType ().Name);
				Assert.That (ex.ParamName, Is.EqualTo ("count"));
			} else {
				Assert.Throws<NotSupportedException> (() => stream.Read (buffer, 0, buffer.Length),
					"{0}.Read() does not throw a NotSupportedException when CanRead is false.", stream.GetType ().Name);

				Assert.ThrowsAsync<NotSupportedException> (async () => await stream.ReadAsync (buffer, 0, buffer.Length),
					"{0}.ReadAsync() does not throw a NotSupportedException when CanRead is false.", stream.GetType ().Name);
			}

			if (stream.CanWrite) {
				ex = Assert.Throws<ArgumentNullException> (() => stream.Write (null, 0, 0),
					"{0}.Write() does not throw an ArgumentNullException when buffer is null.", stream.GetType ().Name);
				Assert.That (ex.ParamName, Is.EqualTo ("buffer"));

				ex = Assert.Throws<ArgumentOutOfRangeException> (() => stream.Write (buffer, -1, 0),
					"{0}.Write() does not throw an ArgumentOutOfRangeException when offset is -1.", stream.GetType ().Name);
				Assert.That (ex.ParamName, Is.EqualTo ("offset"));

				ex = Assert.Throws<ArgumentOutOfRangeException> (() => stream.Write (buffer, buffer.Length + 1, 0),
					"{0}.Write() does not throw an ArgumentOutOfRangeException when offset > buffer length.", stream.GetType ().Name);
				Assert.That (ex.ParamName, Is.EqualTo ("offset"));

				ex = Assert.Throws<ArgumentOutOfRangeException> (() => stream.Write (buffer, 0, -1),
					"{0}.Write() does not throw an ArgumentOutOfRangeException when count is -1.", stream.GetType ().Name);
				Assert.That (ex.ParamName, Is.EqualTo ("count"));

				ex = Assert.Throws<ArgumentOutOfRangeException> (() => stream.Write (buffer, 0, buffer.Length + 1),
					"{0}.Write() does not throw an ArgumentOutOfRangeException when count > buffer length.", stream.GetType ().Name);
				Assert.That (ex.ParamName, Is.EqualTo ("count"));

				ex = Assert.ThrowsAsync<ArgumentNullException> (async () => await stream.WriteAsync (null, 0, 0),
					"{0}.WriteAsync() does not throw an ArgumentNullException when buffer is null.", stream.GetType ().Name);
				Assert.That (ex.ParamName, Is.EqualTo ("buffer"));

				ex = Assert.ThrowsAsync<ArgumentOutOfRangeException> (async () => await stream.WriteAsync (buffer, -1, 0),
					"{0}.WriteAsync() does not throw an ArgumentOutOfRangeException when offset is -1.", stream.GetType ().Name);
				Assert.That (ex.ParamName, Is.EqualTo ("offset"));

				ex = Assert.ThrowsAsync<ArgumentOutOfRangeException> (async () => await stream.WriteAsync (buffer, buffer.Length + 1, 0),
					"{0}.WriteAsync() does not throw an ArgumentOutOfRangeException when offset > buffer length.", stream.GetType ().Name);
				Assert.That (ex.ParamName, Is.EqualTo ("offset"));

				ex = Assert.ThrowsAsync<ArgumentOutOfRangeException> (async () => await stream.WriteAsync (buffer, 0, -1),
					"{0}.WriteAsync() does not throw an ArgumentOutOfRangeException when count is -1.", stream.GetType ().Name);
				Assert.That (ex.ParamName, Is.EqualTo ("count"));

				ex = Assert.ThrowsAsync<ArgumentOutOfRangeException> (async () => await stream.WriteAsync (buffer, 0, buffer.Length + 1),
					"{0}.WriteAsync() does not throw an ArgumentOutOfRangeException when count > buffer length.", stream.GetType ().Name);
				Assert.That (ex.ParamName, Is.EqualTo ("count"));
			} else {
				Assert.Throws<NotSupportedException> (() => stream.Write (buffer, 0, buffer.Length),
					"{0}.Write() does not throw a NotSupportedException when CanWrite is false.", stream.GetType ().Name);

				Assert.ThrowsAsync<NotSupportedException> (async () => await stream.WriteAsync (buffer, 0, buffer.Length),
					"{0}.WriteAsync() does not throw a NotSupportedException when CanWrite is false.", stream.GetType ().Name);
			}

			if (stream.CanSeek) {
				ex = Assert.Throws<ArgumentOutOfRangeException> (() => stream.Seek (0, (SeekOrigin) 255),
					"{0}.Seek() does not throw an ArgumentOutOfRangeException when origin is invalid.", stream.GetType ().Name);
				Assert.That (ex.ParamName, Is.EqualTo ("origin"));
			} else {
				Assert.Throws<NotSupportedException> (() => stream.Seek (0, SeekOrigin.Begin),
					"{0}.Seek() does not throw a NotSupportedException when CanSeek is false.", stream.GetType ().Name);
			}
		}

		[Test]
		public void TestStreamArguments ()
		{
			using (var stream = new MeasuringStream ())
				AssertStreamArguments (stream);

			using (var stream = new MemoryBlockStream ())
				AssertStreamArguments (stream);

			using (var memory = new MemoryStream ()) {
				Assert.Throws<ArgumentNullException> (() => new FilteredStream (null));

				using (var stream = new FilteredStream (memory))
					AssertStreamArguments (stream);
			}

			using (var memory = new MemoryStream ()) {
				Assert.Throws<ArgumentNullException> (() => new BoundedStream (null, 0, 10, true));
				Assert.Throws<ArgumentOutOfRangeException> (() => new BoundedStream (memory, -1, 10, true));
				Assert.Throws<ArgumentOutOfRangeException> (() => new BoundedStream (memory, 5, 1, true));

				using (var stream = new BoundedStream (memory, 0, -1, true))
					AssertStreamArguments (stream);
			}

			using (var memory = new MemoryStream ()) {
				using (var stream = new ChainedStream ()) {
					stream.Add (memory);

					Assert.Throws<ArgumentNullException> (() => stream.Add (null));

					AssertStreamArguments (stream);
				}
			}
		}

		[Test]
		public void TestTnefWriterArguments ()
		{
			using var memory = new MemoryStream ();
			ArgumentException ex;

			ex = Assert.Throws<ArgumentNullException> (() => new TnefWriter (null));
			Assert.That (ex.ParamName, Is.EqualTo ("stream"));
			ex = Assert.Throws<ArgumentOutOfRangeException> (() => new TnefWriter (memory, -1));
			Assert.That (ex.ParamName, Is.EqualTo ("codepage"));

			using var writer = new TnefWriter (memory, 1252, 0, true);
			var buffer = new byte[16];

			ex = Assert.Throws<ArgumentNullException> (() => writer.WriteAttribute (TnefAttributeTag.Subject, (string) null));
			Assert.That (ex.ParamName, Is.EqualTo ("value"));
			ex = Assert.Throws<ArgumentNullException> (() => writer.WriteAttribute (TnefAttributeTag.AttachData, (byte[]) null));
			Assert.That (ex.ParamName, Is.EqualTo ("buffer"));
			ex = Assert.Throws<ArgumentNullException> (() => writer.WriteAttribute (TnefAttributeTag.AttachData, null, 0, 0));
			Assert.That (ex.ParamName, Is.EqualTo ("buffer"));
			ex = Assert.Throws<ArgumentOutOfRangeException> (() => writer.WriteAttribute (TnefAttributeTag.AttachData, buffer, -1, 0));
			Assert.That (ex.ParamName, Is.EqualTo ("startIndex"));
			ex = Assert.Throws<ArgumentOutOfRangeException> (() => writer.WriteAttribute (TnefAttributeTag.AttachData, buffer, 0, buffer.Length + 1));
			Assert.That (ex.ParamName, Is.EqualTo ("length"));
			ex = Assert.Throws<ArgumentException> (() => writer.WriteAttribute (TnefAttributeTag.Null, buffer));
			Assert.That (ex.ParamName, Is.EqualTo ("tag"));
			ex = Assert.Throws<ArgumentException> (() => writer.OpenAttributeStream (TnefAttributeTag.Null));
			Assert.That (ex.ParamName, Is.EqualTo ("tag"));
			ex = Assert.Throws<ArgumentException> (() => writer.OpenPropertyWriter (TnefAttributeTag.Subject));
			Assert.That (ex.ParamName, Is.EqualTo ("tag"));

			ex = Assert.ThrowsAsync<ArgumentNullException> (() => writer.WriteAttributeAsync (TnefAttributeTag.Subject, (string) null));
			Assert.That (ex.ParamName, Is.EqualTo ("value"));
			ex = Assert.ThrowsAsync<ArgumentNullException> (() => writer.WriteAttributeAsync (TnefAttributeTag.AttachData, (byte[]) null));
			Assert.That (ex.ParamName, Is.EqualTo ("buffer"));
			ex = Assert.ThrowsAsync<ArgumentNullException> (() => writer.WriteAttributeAsync (TnefAttributeTag.AttachData, null, 0, 0));
			Assert.That (ex.ParamName, Is.EqualTo ("buffer"));
			ex = Assert.ThrowsAsync<ArgumentOutOfRangeException> (() => writer.WriteAttributeAsync (TnefAttributeTag.AttachData, buffer, -1, 0));
			Assert.That (ex.ParamName, Is.EqualTo ("startIndex"));
			ex = Assert.ThrowsAsync<ArgumentOutOfRangeException> (() => writer.WriteAttributeAsync (TnefAttributeTag.AttachData, buffer, 0, buffer.Length + 1));
			Assert.That (ex.ParamName, Is.EqualTo ("length"));

			using (var stream = writer.OpenAttributeStream (TnefAttributeTag.Body))
				AssertStreamArguments (stream);

			using (var properties = writer.OpenPropertyWriter (TnefAttributeTag.MapiProperties)) {
				ex = Assert.Throws<ArgumentException> (() => properties.WritePropertyTag (new TnefPropertyTag (TnefPropertyId.Body, TnefPropertyType.Unspecified)));
				Assert.That (ex.ParamName, Is.EqualTo ("tag"));
				ex = Assert.Throws<ArgumentException> (() => properties.WritePropertyTag (new TnefNameId (Guid.Empty, 1), TnefPropertyType.Unspecified));
				Assert.That (ex.ParamName, Is.EqualTo ("type"));
				ex = Assert.Throws<ArgumentException> (() => properties.WriteProperty (default));
				Assert.That (ex.ParamName, Is.EqualTo ("property"));

				properties.WritePropertyTag (TnefPropertyTag.SubjectW);
				ex = Assert.Throws<ArgumentNullException> (() => properties.WriteValue ((string) null));
				Assert.That (ex.ParamName, Is.EqualTo ("value"));

				properties.WriteValue ("Subject");
				properties.WritePropertyTag (new TnefPropertyTag (TnefPropertyId.Body, TnefPropertyType.Binary));
				ex = Assert.Throws<ArgumentNullException> (() => properties.WriteValue ((byte[]) null));
				Assert.That (ex.ParamName, Is.EqualTo ("buffer"));
				ex = Assert.Throws<ArgumentNullException> (() => properties.WriteValue (null, 0, 0));
				Assert.That (ex.ParamName, Is.EqualTo ("buffer"));
				ex = Assert.Throws<ArgumentOutOfRangeException> (() => properties.WriteValue (buffer, -1, 0));
				Assert.That (ex.ParamName, Is.EqualTo ("startIndex"));
				ex = Assert.Throws<ArgumentOutOfRangeException> (() => properties.WriteValue (buffer, 0, buffer.Length + 1));
				Assert.That (ex.ParamName, Is.EqualTo ("length"));

				using (var stream = properties.OpenValueStream ())
					AssertStreamArguments (stream);

				properties.WritePropertyTag (TnefPropertyTag.RtfCompressed);
				using (var stream = properties.OpenRtfCompressedStream ())
					AssertStreamArguments (stream);
			}
		}

		[Test]
		public void TestAcceptArguments ()
		{
			Assert.Throws<ArgumentNullException> (() => new MessagePart ().Accept (null));
		}

		[Test]
		public void TestCrc32Arguments ()
		{
			var crc32 = new Crc32 ();
			var buffer = new byte[10];

			Assert.Throws<ArgumentNullException> (() => crc32.Update (null, 0, 0));
			Assert.Throws<ArgumentOutOfRangeException> (() => crc32.Update (buffer, -1, 0));
			Assert.Throws<ArgumentOutOfRangeException> (() => crc32.Update (buffer, 0, 20));
		}

		[Test]
		public void TestMimeMessageBeginEventArgs ()
		{
			Assert.Throws<ArgumentNullException> (() => new MimeMessageBeginEventArgs (null));
			Assert.Throws<ArgumentNullException> (() => new MimeMessageBeginEventArgs (null, new MessagePart ()));
			Assert.Throws<ArgumentNullException> (() => new MimeMessageBeginEventArgs (new MimeMessage (), null));
		}

		[Test]
		public void TestMimeMessageEndEventArgs ()
		{
			Assert.Throws<ArgumentNullException> (() => new MimeMessageEndEventArgs (null));
			Assert.Throws<ArgumentNullException> (() => new MimeMessageEndEventArgs (null, new MessagePart ()));
			Assert.Throws<ArgumentNullException> (() => new MimeMessageEndEventArgs (new MimeMessage (), null));
		}

		[Test]
		public void TestMimeEntityBeginEventArgs ()
		{
			Assert.Throws<ArgumentNullException> (() => new MimeEntityBeginEventArgs (null));
			Assert.Throws<ArgumentNullException> (() => new MimeEntityBeginEventArgs (null, new Multipart ()));
			Assert.Throws<ArgumentNullException> (() => new MimeEntityBeginEventArgs (new MimePart (), null));
		}

		[Test]
		public void TestMimeEntityEndEventArgs ()
		{
			Assert.Throws<ArgumentNullException> (() => new MimeEntityEndEventArgs (null));
			Assert.Throws<ArgumentNullException> (() => new MimeEntityEndEventArgs (null, new Multipart ()));
			Assert.Throws<ArgumentNullException> (() => new MimeEntityEndEventArgs (new MimePart (), null));
		}

		[Test]
		public void TestSmtpUtf8AddressValidatorArguments ()
		{
			Assert.Throws<ArgumentNullException> (() => SmtpUtf8AddressValidator.IsValid ((string) null));
			Assert.Throws<ArgumentNullException> (() => SmtpUtf8AddressValidator.IsValid ((MailboxAddress) null));
			Assert.Throws<ArgumentNullException> (() => SmtpUtf8AddressValidator.TryValidate ((string) null, out _));
			Assert.Throws<ArgumentNullException> (() => SmtpUtf8AddressValidator.TryValidate ((MailboxAddress) null, out _));
			Assert.Throws<ArgumentNullException> (() => SmtpUtf8AddressValidator.IsValid ((string) null, SmtpUtf8AddressValidationOptions.DecodeIdn));
			Assert.Throws<ArgumentNullException> (() => SmtpUtf8AddressValidator.IsValid ((MailboxAddress) null, SmtpUtf8AddressValidationOptions.DecodeIdn));
			Assert.Throws<ArgumentNullException> (() => SmtpUtf8AddressValidator.TryValidate ((string) null, SmtpUtf8AddressValidationOptions.DecodeIdn, out _));
			Assert.Throws<ArgumentNullException> (() => SmtpUtf8AddressValidator.TryValidate ((MailboxAddress) null, SmtpUtf8AddressValidationOptions.DecodeIdn, out _));
		}

		[Test]
		public void TestSmtpAddressValidatorArguments ()
		{
			Assert.Throws<ArgumentNullException> (() => SmtpAddressValidator.IsValid ((string) null));
			Assert.Throws<ArgumentNullException> (() => SmtpAddressValidator.IsValid ((MailboxAddress) null));
			Assert.Throws<ArgumentNullException> (() => SmtpAddressValidator.TryValidate ((string) null, out _));
			Assert.Throws<ArgumentNullException> (() => SmtpAddressValidator.TryValidate ((MailboxAddress) null, out _));
			Assert.Throws<ArgumentNullException> (() => SmtpAddressValidator.IsValid ((string) null, SmtpAddressValidationOptions.AllowIso2022JpLocalPart));
			Assert.Throws<ArgumentNullException> (() => SmtpAddressValidator.IsValid ((MailboxAddress) null, SmtpAddressValidationOptions.AllowIso2022JpLocalPart));
			Assert.Throws<ArgumentNullException> (() => SmtpAddressValidator.TryValidate ((string) null, SmtpAddressValidationOptions.AllowIso2022JpLocalPart, out _));
			Assert.Throws<ArgumentNullException> (() => SmtpAddressValidator.TryValidate ((MailboxAddress) null, SmtpAddressValidationOptions.AllowIso2022JpLocalPart, out _));
		}
	}
}
