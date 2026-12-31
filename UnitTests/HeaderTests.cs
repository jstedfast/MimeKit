//
// HeaderTests.cs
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

namespace UnitTests {
	[TestFixture]
	public class HeaderTests
	{
		static string ByteArrayToString (byte[] text)
		{
			var builder = new StringBuilder ();

			for (int i = 0; i < text.Length; i++)
				builder.Append ((char) text[i]);

			return builder.ToString ();
		}

		static int GetMaxLineLength (string text)
		{
			int current = 0;
			int max = 0;

			for (int i = 0; i < text.Length; i++) {
				if (text[i] == '\r' && text[i + 1] == '\n')
					i++;

				if (text[i] == '\n') {
					max = Math.Max (max, current);
					current = 0;
				} else {
					current++;
				}
			}

			return max;
		}

		[Test]
		public void TestParsedFieldNamePreservesRawBytes ()
		{
			const string name = "Subject";
			var field = Encoding.Latin1.GetBytes (name + " \t");
			var header = new Header (ParserOptions.Default, field, Array.Empty<byte> (), false);

			Assert.That (header.Field, Is.EqualTo (name));
			Assert.That (header.RawField, Is.SameAs (field));

			field = Encoding.Latin1.GetBytes (name + " \u0080\u00ff");
			header = new Header (ParserOptions.Default, field, Array.Empty<byte> (), true);
			Assert.That (header.Field, Is.EqualTo (name + " \u0080\u00ff"));
		}

		[Test]
		public void TestArgumentExceptions  ()
		{
			var header = new Header ("utf-8", HeaderId.Subject, "This is a subject...");

			Assert.Throws<ArgumentException> (() => new Header ("Illegal:char", "value"));
			Assert.Throws<ArgumentException> (() => new Header ("测试文本", "value"));

			Assert.Throws<ArgumentException> (() => new Header ("UTF-8", "Illegal:char", "value"));
			Assert.Throws<ArgumentException> (() => new Header ("UTF-8", "测试文本", "value"));

			Assert.Throws<ArgumentException> (() => new Header (Encoding.UTF8, "Illegal:char", "value"));
			Assert.Throws<ArgumentException> (() => new Header (Encoding.UTF8, "测试文本", "value"));

			Assert.Throws<ArgumentOutOfRangeException> (() => new Header (HeaderId.Unknown, "value"));
			Assert.Throws<ArgumentNullException> (() => new Header (HeaderId.Subject, null));
			Assert.Throws<ArgumentNullException> (() => new Header (null, "value"));
			Assert.Throws<ArgumentException> (() => new Header (string.Empty, "value"));
			Assert.Throws<ArgumentNullException> (() => new Header ("field", null));
			Assert.Throws<ArgumentNullException> (() => new Header ((Encoding) null, HeaderId.Subject, "value"));
			Assert.Throws<ArgumentOutOfRangeException> (() => new Header (Encoding.UTF8, HeaderId.Unknown, "value"));
			Assert.Throws<ArgumentNullException> (() => new Header (Encoding.UTF8, HeaderId.Subject, null));
			Assert.Throws<ArgumentNullException> (() => new Header ((string) null, "field", "value"));
			Assert.Throws<ArgumentNullException> (() => new Header ("utf-8", null, "value"));
			Assert.Throws<ArgumentException> (() => new Header ("utf-8", string.Empty, "value"));
			Assert.Throws<ArgumentNullException> (() => new Header ("utf-8", "field", null));
			Assert.Throws<ArgumentNullException> (() => new Header ((Encoding) null, "field", "value"));
			Assert.Throws<ArgumentNullException> (() => new Header (Encoding.UTF8, null, "value"));
			Assert.Throws<ArgumentException> (() => new Header (Encoding.UTF8, string.Empty, "value"));
			Assert.Throws<ArgumentNullException> (() => new Header (Encoding.UTF8, "field", null));
			Assert.Throws<ArgumentNullException> (() => new Header ((string) null, HeaderId.Subject, "value"));
			Assert.Throws<ArgumentOutOfRangeException> (() => new Header ("utf-8", HeaderId.Unknown, "value"));
			Assert.Throws<ArgumentNullException> (() => new Header ("utf-8", HeaderId.Subject, null));

			// GetValue
			Assert.Throws<ArgumentNullException> (() => header.GetValue ((Encoding) null));
			Assert.Throws<ArgumentNullException> (() => header.GetValue ((string) null));

			// SetValue
			Assert.Throws<ArgumentNullException> (() => header.SetValue (null, Encoding.UTF8, "value"));
			Assert.Throws<ArgumentNullException> (() => header.SetValue (FormatOptions.Default, (Encoding) null, "value"));
			Assert.Throws<ArgumentNullException> (() => header.SetValue (FormatOptions.Default, Encoding.UTF8, null));
			Assert.Throws<ArgumentNullException> (() => header.SetValue (null, "utf-8", "value"));
			Assert.Throws<ArgumentNullException> (() => header.SetValue (FormatOptions.Default, (string) null, "value"));
			Assert.Throws<ArgumentNullException> (() => header.SetValue (FormatOptions.Default, "utf-8", null));
			Assert.Throws<ArgumentNullException> (() => header.SetValue ((Encoding) null, "value"));
			Assert.Throws<ArgumentNullException> (() => header.SetValue (Encoding.UTF8, null));
			Assert.Throws<ArgumentNullException> (() => header.SetValue ((string) null, "value"));
			Assert.Throws<ArgumentNullException> (() => header.SetValue ("utf-8", null));

			// SetRawValue
			Assert.Throws<ArgumentNullException> (() => header.SetRawValue (null));
			Assert.Throws<ArgumentException> (() => header.SetRawValue (Array.Empty<byte> ()));
			Assert.Throws<ArgumentException> (() => header.SetRawValue (Encoding.ASCII.GetBytes ("abc")));
		}

		[Test]
		public void TestCloning ()
		{
			var header = new Header (HeaderId.Comments, "These are some comments.");
			var clone = header.Clone ();

			Assert.That (clone.Id, Is.EqualTo (header.Id), "The cloned header id does not match.");
			Assert.That (clone.Field, Is.EqualTo (header.Field), "The cloned header field does not match.");
			Assert.That (clone.Value, Is.EqualTo (header.Value), "The cloned header value does not match.");
			Assert.That (clone.RawField, Is.EqualTo (header.RawField), "The cloned header raw field does not match.");
			Assert.That (clone.RawValue, Is.EqualTo (header.RawValue), "The cloned header raw value does not match.");
		}

		[Test]
		public void TestToString ()
		{
			var header = new Header ("Subject", "This is a subject...");
			var value = header.ToString ();

			Assert.That (value, Is.EqualTo ("Subject: This is a subject..."));

			header = new Header ("SuBjEcT", "This is a subject...");
			value = header.ToString ();

			Assert.That (value, Is.EqualTo ("SuBjEcT: This is a subject..."));
		}

		[Test]
		public void TestUnfoldNullValue ()
		{
			Assert.That (Header.Unfold (null), Is.EqualTo (string.Empty));
		}

		[Test]
		public void TestAddressHeaderFolding ()
		{
			var expected = " Jeffrey Stedfast <jeff@xamarin.com>, \"Jeffrey A. Stedfast\"" + FormatOptions.Default.NewLine +
				"\t<jeff@xamarin.com>, \"Dr. Gregory House, M.D.\"" + FormatOptions.Default.NewLine +
				"\t<house@princeton-plainsboro-hospital.com>" + FormatOptions.Default.NewLine;
			var header = new Header ("To", "Jeffrey Stedfast <jeff@xamarin.com>, \"Jeffrey A. Stedfast\" <jeff@xamarin.com>, \"Dr. Gregory House, M.D.\" <house@princeton-plainsboro-hospital.com>");
			var raw = ByteArrayToString (header.RawValue);

			Assert.That (raw[raw.Length - 1], Is.EqualTo ('\n'), "The RawValue does not end with a new line.");

			Assert.That (GetMaxLineLength (raw) < FormatOptions.Default.MaxLineLength, Is.True, "The RawValue is not folded properly.");
			Assert.That (raw, Is.EqualTo (expected), "The folded address header does not match the expected value.");
		}

		[Test]
		public void TestInternationalAddressHeaderFolding ()
		{
			var format = FormatOptions.Default.Clone ();
			var header = new Header ("To", "=?utf-8?q?=C4=BDubo=C5=A1?= <lubos@example.com>");

			format.International = true;
			header.SetValue (format, Encoding.UTF8, "Ľuboš <lubos@example.com>");

			var raw = Encoding.UTF8.GetString (header.RawValue);

			Assert.That (raw, Is.EqualTo (" Ľuboš <lubos@example.com>" + format.NewLine));
		}

		static readonly string[] ArcAuthenticationResultsHeaderValues = {
			" i=1; lists.example.org;" + FormatOptions.Default.NewLine + "\tspf=pass smtp.mfrom=jqd@d1.example;" + FormatOptions.Default.NewLine + "\tdkim=pass (1024 - bit key) header.i=@d1.example; dmarc=pass",
			" i=2; gmail.example;" + FormatOptions.Default.NewLine + "\tspf=fail smtp.from=jqd@d1.example;" + FormatOptions.Default.NewLine + "\tdkim=fail (512-bit key) header.i=@example.org; dmarc=fail;" + FormatOptions.Default.NewLine + "\tarc=pass (as.1.lists.example.org=pass, ams.1.lists.example.org=pass)",
			" i=3; gmail.example;" + FormatOptions.Default.NewLine + "\tspf=fail smtp.from=jqd@d1.example;" + FormatOptions.Default.NewLine + "\tdkim=fail (512-bit key) header.i=@example.org; dmarc=fail"+ FormatOptions.Default.NewLine + "\t(this-is-a-really-really-really-long-unbroken-comment-that-will-be-on-a-line-by-itself);" + FormatOptions.Default.NewLine + "\tarc=pass (as.1.lists.example.org=pass, ams.1.lists.example.org=pass)"
		};

		[Test]
		public void TestArcAuthenticationResultsHeaderFolding ()
		{
			var header = new Header ("ARC-Authentication-Results", "");

			foreach (var authResults in ArcAuthenticationResultsHeaderValues) {
				header.SetValue (Encoding.ASCII, authResults.Replace (FormatOptions.Default.NewLine + "\t", " ").Trim ());

				var raw = ByteArrayToString (header.RawValue);

				Assert.That (raw[raw.Length - 1], Is.EqualTo ('\n'), "The RawValue does not end with a new line.");

				Assert.That (raw, Is.EqualTo (authResults + FormatOptions.Default.NewLine), "The folded ARC-Authentication-Results header does not match the expected value.");
			}
		}

		[Test]
		public void TestMessageIdHeaderFolding ()
		{
			var header = new Header ("Message-Id", string.Format ("<{0}@princeton-plainsboro-hospital.com>", Guid.NewGuid ()));
			var expected = " " + header.Value + FormatOptions.Default.NewLine;
			var raw = ByteArrayToString (header.RawValue);

			Assert.That (raw[raw.Length - 1], Is.EqualTo ('\n'), "The RawValue does not end with a new line.");

			Assert.That (raw, Is.EqualTo (expected), "The folded Message-Id header does not match the expected value.");
		}

		[Test]
		public void TestDispositionNotificationOptionsHeaderFolding ()
		{
			var header = new Header ("Disposition-Notification-Options", "  signed-receipt-protocol = required,pkcs7-signature;  signed-receipt-micalg = required,sha256");
			var raw = ByteArrayToString (header.RawValue);

			Assert.That (raw, Is.EqualTo (" signed-receipt-protocol=required,pkcs7-signature;" + FormatOptions.Default.NewLine + "\tsigned-receipt-micalg=required,sha256" + FormatOptions.Default.NewLine));
		}

		[Test]
		public void TestSubjectHeaderFolding ()
		{
			const string expected = " =?utf-8?b?0KLQtdGB0YLQvtCy0YvQuSDQt9Cw0LM=?=\n =?utf-8?b?0L7Qu9C+0LLQvtC6INC/0LjRgdGM0Lw=?= =?utf-8?b?0LA=?=\n";
			var header = new Header ("Subject", "Тестовый заголовок письма");
			var actual = ByteArrayToString (header.RawValue).Replace ("\r", "");

			Assert.That (actual, Is.EqualTo (expected));
		}

		[Test]
		public void TestLongUnstructuredHeaderFoldingAtSurrogatePair ()
		{
			var format = FormatOptions.Default.Clone ();
			var header = new Header ("Subject", string.Empty);

			format.MaxLineLength = 60;
			format.NewLineFormat = NewLineFormat.Unix;

			header.SetValue (format, Encoding.UTF8, new string ('a', 50) + "😀" + new string ('b', 20));

			var raw = Encoding.ASCII.GetString (header.RawValue);

			// the surrogate pair must not be split across encoded-words
			Assert.That (raw, Is.EqualTo (" =?utf-8?q?aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa?=\n =?utf-8?q?aaaaaaaaaaaaaaa=F0=9F=98=80bbbbbbbbbbbbbbbbbbb?=\n =?utf-8?q?b?=\n"));
		}

		static readonly string[] ReceivedHeaderValues = {
			// Syntactically normal Received headers
			" from thumper.bellcore.com by greenbush.bellcore.com (4.1/4.7)\r\n\tid <AA01648> for nsb; Fri, 29 Nov 91 07:13:33 EST\r\n",
			" from joyce.cs.su.oz.au by thumper.bellcore.com (4.1/4.7)\r\n\tid <AA11898> for nsb@greenbush; Fri, 29 Nov 91 07:11:57 EST\r\n",
			" from Messages.8.5.N.CUILIB.3.45.SNAP.NOT.LINKED.greenbush.galaxy.sun4.41\r\n\tvia MS.5.6.greenbush.galaxy.sun4_41; Fri, 12 Jun 1992 13:29:05 -0400 (EDT)\r\n",
			" from sqhilton.pc.cs.cmu.edu by po3.andrew.cmu.edu (5.54/3.15)\r\n\tid <AA21478> for beatty@cosmos.vlsi.cs.cmu.edu; Wed, 26 Aug 92 22:14:07 EDT\r\n",
			" from [127.0.0.1] by [127.0.0.1] id <AA21478> with sendmail (v1.8)\r\n\tfor <beatty@cosmos.vlsi.cs.cmu.edu>; Wed, 26 Aug 92 22:14:07 EDT\r\n",

			// Non-standard Received headers that actually exist in the wild

			// "Microsoft SMTP Server" and "Frontend Transport" are not single-word values but according to rfc5321, they should be...
			" from us-smtp-delivery-105.mimecast.com (216.205.24.105)\r\n\tby BN3NAM04FT018.mail.protection.outlook.com (10.152.92.162) with Microsoft\r\n\tSMTP Server (version=TLS1_2, cipher=TLS_ECDHE_RSA_WITH_AES_256_CBC_SHA384)\r\n\tid 15.20.1835.13 via Frontend Transport; Tue, 30 Apr 2019 19:10:19 +0000\r\n",

			// Nested comments
			" from [67.219.246.196] (using TLSv1.2 with cipher DHE-RSA-AES256-GCM-SHA384 (256 bits))\r\n\tby server-2.bemta.az-c.us-east-1.aws.symcld.net id 11/DD-19573-41C55BC5;\r\n\tTue, 16 Apr 2019 04:37:40 +0000\r\n",

			// No clauses
			" (qmail 16244 invoked from network); 16 Apr 2019 04:37:38 -0000\r\n",

			// Multiple comments in the 'from' clause
			// FIXME: This SHOULD fold this way:
			//" from relay301.mycloudmailbox.com (unknown [207.126.101.249])\r\n\t(using TLSv1.2 with cipher ECDHE-RSA-AES128-SHA256 (128/128 bits))\r\n\t(No client certificate requested)\r\n\tby S15-GW103.mycloudmailbox.com (Postfix) with ESMTPS id 44th580QHjz2SnDr\r\n\tfor <unit-tests@mimekit.net>; Tue, 30 Apr 2019 08:42:52 -0400 (EDT)\r\n",
			// but this is how we currently fold it:
			" from relay301.mycloudmailbox.com (unknown [207.126.101.249]) (using TLSv1.2 with cipher ECDHE-RSA-AES128-SHA256 (128/128 bits)) (No client certificate requested)\r\n\tby S15-GW103.mycloudmailbox.com (Postfix) with ESMTPS id 44th580QHjz2SnDr\r\n\tfor <unit-tests@mimekit.net>; Tue, 30 Apr 2019 08:42:52 -0400 (EDT)\r\n",

			// Absolute yikes
			//" from  [()] by  () (MDaemon PRO v18.5.1) id md50900000001.msg;\r\n\tTue, 30 Apr 2019 11:19:43 -0400\r\n",

			// Incomplete comments
			" (incomplete comment\r\n",
			" from (incomplete comment\r\n",
			" by (incomplete comment\r\n",
			" via (incomplete comment\r\n",
			" with (incomplete comment\r\n",
			" id (incomplete comment\r\n",
			" for (incomplete comment\r\n",

			// Make sure long (incomplete) comments get folded properly
			" from thumper.bellcore.com\r\n\tby greenbush.bellcore.com (this is an incomplete comment that is really really long in order to enforce folding...\r\n",
		};

		[Test]
		public void TestReceivedHeaderFolding ()
		{
			var options = FormatOptions.Default.Clone ();
			var header = new Header ("Received", "");

			foreach (var received in ReceivedHeaderValues) {
				var unfolded = received.Replace ("\r\n\t", " ").Trim ();
				string folded;

				// test DOS format
				options.NewLineFormat = NewLineFormat.Dos;
				header.SetValue (options, Encoding.ASCII, unfolded);
				folded = ByteArrayToString (header.RawValue);

				Assert.That (folded, Is.EqualTo (received), $"The folded Received header does not match the expected value (DOS): {folded}");

				// test UNIX format
				var expected = received.Replace ("\r\n", "\n");
				options.NewLineFormat = NewLineFormat.Unix;
				header.SetValue (options, Encoding.ASCII, unfolded);
				folded = ByteArrayToString (header.RawValue);

				Assert.That (folded, Is.EqualTo (expected), $"The folded Received header does not match the expected value (UNIX): {folded}");
			}
		}

		[Test]
		public void TestReferencesHeaderFolding ()
		{
			var expected = new StringBuilder ();

			expected.AppendFormat (" <{0}@princeton-plainsboro-hospital.com>", Guid.NewGuid ());
			for (int i = 0; i < 5; i++)
				expected.AppendFormat ("{0}\t<{1}@princeton-plainsboro-hospital.com>", FormatOptions.Default.NewLine, Guid.NewGuid ());

			expected.Append (FormatOptions.Default.NewLine);

			var header = new Header ("References", expected.ToString ());
			var raw = ByteArrayToString (header.RawValue);

			Assert.That (raw[raw.Length - 1], Is.EqualTo ('\n'), "The RawValue does not end with a new line.");

			Assert.That (raw, Is.EqualTo (expected.ToString ()), "The folded References header does not match the expected value.");
		}

		[Test]
		public void TestDkimSignatureHeaderFolding ()
		{
			var header = new Header ("UTF-8", "DKIM-Signature", "v=1; a=rsa-sha256; c=simple/simple; d=maillist.codeproject.com; s=mail; t=1435835767; bh=tiafHSAvEg4GPJlbkR6e7qr1oydTj+ZXs392TcHwwvs=; h=MIME-Version:From:To:Date:Subject:Content-Type:Content-Transfer-Encoding:Message-Id; b=Qtgo0bWwT0H18CxD2+ey8/382791TBNYtZ8VOLlXxxsbw5fab8uEo53o5tPun6kNx4khmJx/yWowvrCOAcMoqgNO7Hb7JB8NR7eNyOvtLKCG34AfDZyHNcTZHR/QnBpRKHssu5w2CQDUAjKnuGKRW95LCMMX3r924dErZOJnGhs=");
			var expected = " v=1; a=rsa-sha256; c=simple/simple;\n\td=maillist.codeproject.com; s=mail; t=1435835767;\n\tbh=tiafHSAvEg4GPJlbkR6e7qr1oydTj+ZXs392TcHwwvs=;\n\th=MIME-Version:From:To:Date:Subject:Content-Type:Content-Transfer-Encoding:\n\tMessage-Id;\n\tb=Qtgo0bWwT0H18CxD2+ey8/382791TBNYtZ8VOLlXxxsbw5fab8uEo53o5tPun6kNx4khmJx/yWo\n\twvrCOAcMoqgNO7Hb7JB8NR7eNyOvtLKCG34AfDZyHNcTZHR/QnBpRKHssu5w2CQDUAjKnuGKRW95L\n\tCMMX3r924dErZOJnGhs=\n";
			var raw = ByteArrayToString (header.RawValue);

			expected = expected.Replace ("\n", Environment.NewLine);

			Assert.That (raw, Is.EqualTo (expected), "The RawValue does not match the expected value.");
		}

		[Test]
		public void TestDkimSignatureHeaderFoldingWithZ ()
		{
			var header = new Header ("UTF-8", "DKIM-Signature", "v=1; a=rsa-sha256; c=simple/simple; d=maillist.codeproject.com; s=mail; t=1435835767; bh=tiafHSAvEg4GPJlbkR6e7qr1oydTj+ZXs392TcHwwvs=; z=MIME-Version|From|To|Date|Subject|Content-Type|Content-Transfer-Encoding|Message-Id; b=Qtgo0bWwT0H18CxD2+ey8/382791TBNYtZ8VOLlXxxsbw5fab8uEo53o5tPun6kNx4khmJx/yWowvrCOAcMoqgNO7Hb7JB8NR7eNyOvtLKCG34AfDZyHNcTZHR/QnBpRKHssu5w2CQDUAjKnuGKRW95LCMMX3r924dErZOJnGhs=");
			var expected = " v=1; a=rsa-sha256; c=simple/simple;\n\td=maillist.codeproject.com; s=mail; t=1435835767;\n\tbh=tiafHSAvEg4GPJlbkR6e7qr1oydTj+ZXs392TcHwwvs=;\n\tz=MIME-Version|From|To|Date|Subject|Content-Type|Content-Transfer-Encoding|\n\tMessage-Id;\n\tb=Qtgo0bWwT0H18CxD2+ey8/382791TBNYtZ8VOLlXxxsbw5fab8uEo53o5tPun6kNx4khmJx/yWo\n\twvrCOAcMoqgNO7Hb7JB8NR7eNyOvtLKCG34AfDZyHNcTZHR/QnBpRKHssu5w2CQDUAjKnuGKRW95L\n\tCMMX3r924dErZOJnGhs=\n";
			var raw = ByteArrayToString (header.RawValue);

			expected = expected.Replace ("\n", Environment.NewLine);

			Assert.That (raw, Is.EqualTo (expected), "The RawValue does not match the expected value.");
		}

		[Test]
		public void TestReformatDkimSignature ()
		{
			var expected = " v=1; a=rsa-sha256; c=simple/simple;\n\td=maillist.codeproject.com; s=mail; t=1435835767;\n\tbh=tiafHSAvEg4GPJlbkR6e7qr1oydTj+ZXs392TcHwwvs=;\n\th=MIME-Version:From:To:Date:Subject:Content-Type:Content-Transfer-Encoding:\n\tMessage-Id;\n\tb=Qtgo0bWwT0H18CxD2+ey8/382791TBNYtZ8VOLlXxxsbw5fab8uEo53o5tPun6kNx4khmJx/yWo\n\twvrCOAcMoqgNO7Hb7JB8NR7eNyOvtLKCG34AfDZyHNcTZHR/QnBpRKHssu5w2CQDUAjKnuGKRW95L\n\tCMMX3r924dErZOJnGhs=\n";
			var options = FormatOptions.Default.Clone ();
			options.NewLineFormat = NewLineFormat.Dos;
			options.International = true;

			var rawValue = Encoding.UTF8.GetBytes (expected);
			var header = new Header (ParserOptions.Default, HeaderId.DkimSignature, "DKIM-Signature", rawValue);

			// reformat it the way it would be reformatted by MimeMessage.WriteTo()
			var result = Encoding.UTF8.GetString (header.GetRawValue (options));

			Assert.That (result, Is.EqualTo (expected));
		}

		[Test]
		public void TestUnstructuredHeaderFolding ()
		{
			var header = new Header ("Subject", "This is a subject value that should be long enough to force line wrapping to keep the line length under the 78 character limit.");
			var raw = ByteArrayToString (header.RawValue);

			Assert.That (raw[raw.Length - 1], Is.EqualTo ('\n'), "The RawValue does not end with a new line.");

			Assert.That (GetMaxLineLength (raw), Is.LessThanOrEqualTo (FormatOptions.Default.MaxLineLength), "The RawValue is not folded properly.");

			var unfolded = Header.Unfold (raw);
			Assert.That (unfolded, Is.EqualTo (header.Value), "Unfolded header does not match the original header value.");
		}

		[Test]
		public void TestUnstructuredHeaderFoldingWithLongWhitespace ()
		{
			var spaces = new string (' ', 78);
			var original = $"This is a header value with a really long sequence of {spaces} and such";
			string folded, unfolded;

			folded = Header.Fold (FormatOptions.Default, "Subject", original);
			unfolded = Header.Unfold (folded);

			Assert.That (folded[folded.Length - 1], Is.EqualTo ('\n'), "The folded header does not end with a new line.");
			Assert.That (GetMaxLineLength (folded), Is.LessThanOrEqualTo (FormatOptions.Default.MaxLineLength), "The RawValue is not folded properly.");
			Assert.That (unfolded, Is.EqualTo (original), "Unfolded header does not match the original header value.");
		}

		[Test]
		public void TestSimpleInternationalizedUnstructuredHeaderFolding ()
		{
			var options = FormatOptions.Default.Clone ();
			string original, folded, unfolded;

			options.International = true;

			original = "This is a subject value that should be long enough to force line wrapping to keep the line length under the 78 character limit.";
			folded = Header.Fold (options, "Subject", original);
			unfolded = Header.Unfold (folded);

			Assert.That (folded[folded.Length - 1], Is.EqualTo ('\n'), "The folded header does not end with a new line.");
			Assert.That (GetMaxLineLength (folded), Is.LessThan (FormatOptions.Default.MaxLineLength), "The raw header value is not folded properly. ");
			Assert.That (unfolded, Is.EqualTo (original), "Unfolded header does not match the original header value.");
		}

		[Test]
		public void TestArabicInternationalizedUnstructuredHeaderFolding ()
		{
			var options = FormatOptions.Default.Clone ();
			string original, folded, unfolded;

			options.International = true;

			original = "هل تتكلم اللغة الإنجليزية /العربية؟" + "هل تتكلم اللغة الإنجليزية /العربية؟" + "هل تتكلم اللغة الإنجليزية /العربية؟" + "هل تتكلم اللغة الإنجليزية /العربية؟" + "هل تتكلم اللغة الإنجليزية /العربية؟";
			folded = Header.Fold (options, "Subject", original);
			unfolded = Header.Unfold (folded);

			Assert.That (folded[folded.Length - 1], Is.EqualTo ('\n'), "The folded header does not end with a new line.");
			Assert.That (GetMaxLineLength (folded), Is.LessThan (FormatOptions.Default.MaxLineLength), "The raw header value is not folded properly. ");
			Assert.That (unfolded, Is.EqualTo (original), "Unfolded header does not match the original header value.");
		}

		[Test]
		public void TestInternationalizedUnstructuredHeaderSupplementaryRoundTrip ()
		{
			var options = FormatOptions.Default.Clone ();
			options.International = true;
			options.MaxLineLength = 60;
			options.NewLineFormat = NewLineFormat.Unix;
			var original = new string ('a', 50) + "\U0001F600" + new string ('b', 20);
			var header = new Header (HeaderId.Subject, "");
			header.SetValue (options, Encoding.UTF8, original);
			var serialized = Encoding.ASCII.GetBytes ("Subject:").Concat (header.RawValue).ToArray ();
			Assert.That (Header.TryParse (serialized, out var parsed), Is.True);

			Assert.That (parsed.Value, Is.EqualTo (original));
		}

		[Test]
		public void TestJapaneseInternationalizedUnstructuredHeaderFolding ()
		{
			var options = FormatOptions.Default.Clone ();
			string original, folded, unfolded;

			options.International = true;

			original = "狂ったこの世で狂うなら気は確かだ。" + "狂ったこの世で狂うなら気は確かだ。" + "狂ったこの世で狂うなら気は確かだ。" + "狂ったこの世で狂うなら気は確かだ。";
			folded = Header.Fold (options, "Subject", original);
			Assert.That (Header.TryParse (Encoding.UTF8.GetBytes ("Subject:" + folded), out var parsed), Is.True);
			unfolded = parsed.Value;

			Assert.That (folded[folded.Length - 1], Is.EqualTo ('\n'), "The folded header does not end with a new line.");
			Assert.That (GetMaxLineLength (folded), Is.LessThan (FormatOptions.Default.MaxLineLength), "The raw header value is not folded properly.");
			Assert.That (unfolded, Is.EqualTo (original), "Unfolded header does not match the original header value.");
		}

		[Test]
		public void TestReallyLongWordHeaderFolding ()
		{
			const string original = "This is a header value with_a_really_really_really_long_word_that_will_need_to_be_broken_up_in_order_to_fold";
			var options = FormatOptions.Default.Clone ();
			string folded, unfolded;

			folded = Header.Fold (options, "Subject", original);
			Assert.That (Header.TryParse (Encoding.UTF8.GetBytes ("Subject:" + folded), out var parsed), Is.True);
			unfolded = parsed.Value;

			Assert.That (folded[folded.Length - 1], Is.EqualTo ('\n'), "The folded header does not end with a new line.");
			Assert.That (GetMaxLineLength (folded), Is.LessThanOrEqualTo (FormatOptions.Default.MaxLineLength), "The raw header value is not folded properly.");
			Assert.That (unfolded, Is.EqualTo (original), "Unfolded header does not match the original header value.");
		}

		static readonly string[] InternationalizedUnstructuredHeaderValues = {
			new string ('a', 120),
			new string ('a', 60),
			new string ('a', 59),
			string.Concat (Enumerable.Repeat ("\u65e5\u672c\u8a9e", 30)),
			string.Concat (Enumerable.Repeat ("\U0001F600", 40)),
			new string ('a', 50) + "\U0001F600" + new string ('b', 20),
			"short  " + new string ('a', 80) + "   next\t\t" + new string ('b', 80) + "  end",
			new string ('a', 80) + "   \u65e5\u672c\u8a9e   " + new string ('b', 80),
			new string ('a', 80) + new string (' ', 80) + new string ('b', 80),
			new string ('a', 80) + new string (' ', 80) + string.Concat (Enumerable.Repeat ("b\U0001F600", 40)),
			"before" + new string (' ', 80) + "after",
			"with_a_really_really_really_long_word_that_will_need_to_be_broken_up_in_order_to_fold",
			"short  \u65e5\u672c\u8a9e  \U0001F600"
		};

		[Test]
		public void TestInternationalizedUnstructuredHeaderRoundTrip (
			[ValueSource (nameof (InternationalizedUnstructuredHeaderValues))] string original,
			[Values (NewLineFormat.Unix, NewLineFormat.Dos)] NewLineFormat newLineFormat,
			[Values (60, 78)] int maxLineLength,
			[Values (false, true)] bool allowMixedHeaderCharsets)
		{
			var options = FormatOptions.Default.Clone ();
			options.International = true;
			options.MaxLineLength = maxLineLength;
			options.NewLineFormat = newLineFormat;
			options.AllowMixedHeaderCharsets = allowMixedHeaderCharsets;
			var header = new Header (HeaderId.Subject, "");
			header.SetValue (options, Encoding.UTF8, original);
			var serialized = Encoding.ASCII.GetBytes ("Subject:").Concat (header.RawValue).ToArray ();
			var raw = new UTF8Encoding (false, true).GetString (header.RawValue);

			Assert.That (Header.TryParse (serialized, out var parsed), Is.True);
			Assert.That (parsed.Value, Is.EqualTo (original));
			Assert.That (raw.EndsWith (options.NewLine, StringComparison.Ordinal), Is.True);
			Assert.That (GetMaxLineLength (raw), Is.LessThanOrEqualTo (options.MaxLineLength));
			foreach (var word in raw.Split (new[] { ' ', '\t', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
				.Where (word => word.StartsWith ("=?", StringComparison.Ordinal)))
				Assert.That (word.Length, Is.LessThanOrEqualTo (75));
			if (newLineFormat == NewLineFormat.Unix)
				Assert.That (raw, Does.Not.Contain ("\r"));
			else
				Assert.That (raw.Replace ("\r\n", ""), Does.Not.Contain ("\n"));

			if (original.Length < 30)
				Assert.That (raw, Is.EqualTo (" " + original + options.NewLine));
		}

		[Test]
		public void TestJapaneseUTF8HeaderDecoding ()
		{
			const string input = "Subject: =?UTF-8?B?RndkOiDjgI7jg53jgrHjg6Ljg7Mgzqnjg6vjg5Pjg7zjg7vOseOCteODleOCoeOCpOOCog==?= =?UTF-8?B?44CP44KS44OX44Os44Kk44GV44KM44Gf55qG44GV44G+44G4IDcyMOeorumhnuOBruODneOCseODog==?= =?UTF-8?B?44Oz44GM5Yui44Ge44KN44GE77yBM0RT5pyA5paw44K944OV44OI44Gu44GK44GX44KJ44Gb44Gn44GZ?=";
			const string expected = "Fwd: 『ポケモン Ωルビー・αサファイア』をプレイされた皆さまへ 720種類のポケモンが勢ぞろい！3DS最新ソフトのおしらせです";
			Header header;

			Assert.That (Header.TryParse (input, out header), Is.True, "Failed to parse Japanese Subject header.");
			Assert.That (header.Id, Is.EqualTo (HeaderId.Subject), "HeaderId does not match");
			Assert.That (header.Value, Is.EqualTo (expected), "Subject values do not match.");
		}

		[Test]
		public void TestJapaneseISO2022JPHeaderDecoding ()
		{
			const string input = "Subject: =?ISO-2022-JP?B?GyRCRnxLXDhsJWEhPCVrJUYlOSVIGyhCICh0ZXN0aW5nIEph?=\n =?ISO-2022-JP?B?cGFuZXNlIGVtYWlscyk=?=";
			const string expected = "日本語メールテスト (testing Japanese emails)";
			Header header;

			Assert.That (Header.TryParse (input, out header), Is.True, "Failed to parse Japanese Subject header.");
			Assert.That (header.Id, Is.EqualTo (HeaderId.Subject), "HeaderId does not match");
			Assert.That (header.Value, Is.EqualTo (expected), "Subject values do not match.");
		}

		[Test]
		public void TestRawUTF8HeaderDecoding ()
		{
			const string input = "Subject: Fwd: 『ポケモン Ωルビー・αサファイア』をプレイされた皆さまへ 720種類のポケモンが勢ぞろい！3DS最新ソフトのおしらせです";
			const string expected = "Fwd: 『ポケモン Ωルビー・αサファイア』をプレイされた皆さまへ 720種類のポケモンが勢ぞろい！3DS最新ソフトのおしらせです";
			var buffer = Encoding.UTF8.GetBytes (input);
			Header header;

			Assert.That (Header.TryParse (buffer, out header), Is.True, "Failed to parse raw UTF-8 Subject header.");
			Assert.That (header.Id, Is.EqualTo (HeaderId.Subject), "HeaderId does not match");
			Assert.That (header.Value, Is.EqualTo (expected), "Subject values do not match.");

			Assert.That (Header.TryParse (buffer, 0, buffer.Length, out header), Is.True, "Failed to parse raw UTF-8 Subject header.");
			Assert.That (header.Id, Is.EqualTo (HeaderId.Subject), "HeaderId does not match");
			Assert.That (header.GetValue ("utf-8"), Is.EqualTo (expected), "Subject values do not match.");
		}

		[Test]
		public void TestParserCanonicalization ()
		{
			Assert.That (Header.TryParse ("Content-Type: text/plain", out var header), Is.True, "TryParse");
			Assert.That (header.Field, Is.EqualTo ("Content-Type"), "Field");
			Assert.That (header.Value, Is.EqualTo ("text/plain"), "Value");
			Assert.That (header.RawValue[header.RawValue.Length - 1], Is.EqualTo ((byte) '\n'), "RawValue should end with a new-line");
		}

		[Test]
		public void TestParseInvalidHeader ()
		{
			const string input = "This is invalid";
			var raw = Encoding.ASCII.GetBytes (input);

			Assert.That (Header.TryParse (input, out _), Is.False, "TryParse(string)");
			Assert.That (Header.TryParse (raw, 0, raw.Length, out _), Is.False, "TryParse(byte[])");
		}

		[Test]
		public void TestToHeaderId ()
		{
			HeaderId parsed;
			string name;

			foreach (HeaderId value in Enum.GetValues (typeof (HeaderId))) {
				if (value == HeaderId.Unknown)
					continue;

				name = value.ToHeaderName ().ToUpperInvariant ();
				parsed = name.ToHeaderId ();

				Assert.That (parsed, Is.EqualTo (value), $"Failed to parse the HeaderId value for {value}");
			}

			parsed = "X-MadeUp-Header".ToHeaderId ();

			Assert.That (parsed, Is.EqualTo (HeaderId.Unknown), "Failed to parse the made-up header value");

			Assert.That (((HeaderId) 1025).ToHeaderName (), Is.EqualTo ("Unknown"), "Unknown HeaderId");
		}

		[Test]
		public void TestSetRawValue ()
		{
			var header = new Header (HeaderId.Subject, "This is the subject");
			var rawValue = Encoding.ASCII.GetBytes ("This is the\n raw subject\n");
			var format = FormatOptions.Default.Clone ();
			format.International = true;

			header.SetRawValue (rawValue);

			var value = header.GetRawValue (format);
			Assert.That (value.Length, Is.EqualTo (rawValue.Length), "Length");
			for (int i = 0; i < rawValue.Length; i++)
				Assert.That (value[i], Is.EqualTo (rawValue[i]), $"rawValue[{i}]");
		}

		static string EncodeMailbox (FormatOptions options, string field, MailboxAddress mailbox)
		{
			var list = new InternetAddressList ();
			var builder = new StringBuilder (" ");
			int lineLength = field.Length;

			list.Add (mailbox);
			list.Encode (options, builder, true, ref lineLength);
			builder.Append (options.NewLine);

			return builder.ToString ();
		}

		static void TestReformatAddressHeader (FormatOptions options, MailboxAddress mailbox)
		{
			// encode the mailbox the way it would be encoded if it was added to MimeMessage.From
			var encoded = EncodeMailbox (FormatOptions.Default, "From: ", mailbox);
			var rawValue = Encoding.UTF8.GetBytes (encoded);
			var header = new Header (ParserOptions.Default, HeaderId.From, "From", rawValue);

			// reformat it the way it would be reformatted by MimeMessage.WriteTo()
			var result = Encoding.UTF8.GetString (header.GetRawValue (options));
			var expected = EncodeMailbox (options, "From: ", mailbox);

			Assert.That (result, Is.EqualTo (expected));
		}

		[Test]
		public void TestReformatAddressHeaderWithInnerQuotedString ()
		{
			var mailbox = new MailboxAddress ("John \"Jacob Jingle Heimer\" Schmidt", "example@example.com");
			var options = FormatOptions.Default.Clone ();
			options.NewLineFormat = NewLineFormat.Dos;
			options.International = true;

			TestReformatAddressHeader (options, mailbox);
		}

		[Test]
		public void TestReformatAddressHeaderWithInnerUnicodeQuotedString1 ()
		{
			var mailbox = new MailboxAddress ("John \"點看@名がドメイン Jacob Jingle Heimer\" Schmidt", "example@example.com");
			var options = FormatOptions.Default.Clone ();
			options.NewLineFormat = NewLineFormat.Dos;
			options.International = true;

			TestReformatAddressHeader (options, mailbox);
		}

		[Test]
		public void TestReformatAddressHeaderWithInnerUnicodeQuotedString2 ()
		{
			var mailbox = new MailboxAddress ("John \"Jacob Jingle 點看@名がドメイン Heimer\" Schmidt", "example@example.com");
			var options = FormatOptions.Default.Clone ();
			options.NewLineFormat = NewLineFormat.Dos;
			options.International = true;

			TestReformatAddressHeader (options, mailbox);
		}

		[Test]
		public void TestReformatAddressHeaderWithInnerUnicodeQuotedString3 ()
		{
			var mailbox = new MailboxAddress ("John \"Jacob Jingle Heimer 點看@名がドメイン\" Schmidt", "example@example.com");
			var options = FormatOptions.Default.Clone ();
			options.NewLineFormat = NewLineFormat.Dos;
			options.International = true;

			TestReformatAddressHeader (options, mailbox);
		}

		[Test]
		public void TestReformatAddressHeaderWithInnerUnicodeComment ()
		{
			var mailbox = new MailboxAddress ("John (Jacob Jingle Heimer) Schmidt", "example@example.com");
			var options = FormatOptions.Default.Clone ();
			options.NewLineFormat = NewLineFormat.Dos;
			options.International = true;

			TestReformatAddressHeader (options, mailbox);
		}

		[Test]
		public void TestReformatAddressHeaderWithInnerUnicodeComment1 ()
		{
			var mailbox = new MailboxAddress ("John (點看@名がドメイン Jacob Jingle Heimer) Schmidt", "example@example.com");
			var options = FormatOptions.Default.Clone ();
			options.NewLineFormat = NewLineFormat.Dos;
			options.International = true;

			TestReformatAddressHeader (options, mailbox);
		}

		[Test]
		public void TestReformatAddressHeaderWithInnerUnicodeComment2 ()
		{
			var mailbox = new MailboxAddress ("John (Jacob Jingle 點看@名がドメイン Heimer) Schmidt", "example@example.com");
			var options = FormatOptions.Default.Clone ();
			options.NewLineFormat = NewLineFormat.Dos;
			options.International = true;

			TestReformatAddressHeader (options, mailbox);
		}

		[Test]
		public void TestReformatAddressHeaderWithInnerUnicodeComment3 ()
		{
			var mailbox = new MailboxAddress ("John (Jacob Jingle Heimer 點看@名がドメイン) Schmidt", "example@example.com");
			var options = FormatOptions.Default.Clone ();
			options.NewLineFormat = NewLineFormat.Dos;
			options.International = true;

			TestReformatAddressHeader (options, mailbox);
		}

		[Test]
		public void TestReformatAddressHeaderWithLongSentenceWithCommas ()
		{
			var mailbox = new MailboxAddress ("Once upon a time, back when things that are old now were new, there lived a man with a very particular set of skills.", "example@example.com");
			var options = FormatOptions.Default.Clone ();
			options.NewLineFormat = NewLineFormat.Dos;
			options.International = true;

			TestReformatAddressHeader (options, mailbox);
		}

		static readonly string[] AddressInjectionNames = {
			"A\r\nReply-To: a@evil.test\r\nX: z",
			"A\r\n\r\nReply-To: a@evil.test\r\nX: z",
			"A\nReply-To: a@evil.test",
			"A\rReply-To: a@evil.test"
		};

		[Test]
		public void TestReformatInternationalAddressHeaderWithEncodedLineBreaks ([ValueSource (nameof (AddressInjectionNames))] string name,
			[Values (false, true)] bool quotedPrintable, [Values (false, true)] bool group,
			[Values (NewLineFormat.Dos, NewLineFormat.Unix)] NewLineFormat newLineFormat)
		{
			var encoded = quotedPrintable
				? "=?utf-8?q?" + name.Replace ("\r", "=0D").Replace ("\n", "=0A").Replace (" ", "_").Replace (":", "=3A").Replace ("@", "=40").Replace (".", "=2E") + "?="
				: "=?utf-8?b?" + Convert.ToBase64String (Encoding.UTF8.GetBytes (name)) + "?=";
			var rawValue = Encoding.UTF8.GetBytes (" " + encoded + (group ? ": sender@example.test;" : " <sender@example.test>") + "\r\n");
			var field = group ? "To" : "From";
			var header = new Header (ParserOptions.Default, group ? HeaderId.To : HeaderId.From, field, rawValue);
			var options = FormatOptions.Default.Clone ();
			options.International = true;
			options.NewLineFormat = newLineFormat;
			var cleanName = name.Replace ("\r", "").Replace ("\n", "");
			var expectedAddresses = new InternetAddressList ();
			if (group)
				expectedAddresses.Add (new GroupAddress (cleanName, new[] { new MailboxAddress ("", "sender@example.test") }));
			else
				expectedAddresses.Add (new MailboxAddress (cleanName, "sender@example.test"));
			var expected = new StringBuilder (" ");
			int lineLength = field.Length + 2;
			expectedAddresses.Encode (options, expected, true, ref lineLength);
			expected.Append (options.NewLine);

			Assert.That (InternetAddressList.Parse (rawValue)[0].Name, Is.EqualTo (name), "Encoded-word contains line breaks");
			Assert.That (Encoding.UTF8.GetString (header.GetRawValue (options)), Is.EqualTo (expected.ToString ()), "No injected header lines");
		}

		[Test]
		public void TestReformatAddressHeaderToInternational ()
		{
			var mailbox = new MailboxAddress ("點看@名がドメイン", "example@example.com");
			var options = FormatOptions.Default.Clone ();
			options.NewLineFormat = NewLineFormat.Dos;
			options.International = true;

			TestReformatAddressHeader (options, mailbox);
		}

		[Test]
		public void TestReformatAddressHeaderFromInternational ()
		{
			var mailbox = new MailboxAddress ("點看@名がドメイン", "example@example.com");
			var options = FormatOptions.Default.Clone ();
			options.NewLineFormat = NewLineFormat.Dos;
			options.International = true;

			// encode the mailbox as international
			var encoded = EncodeMailbox (options, "From: ", mailbox);
			var rawValue = Encoding.UTF8.GetBytes (encoded);
			var header = new Header (ParserOptions.Default, HeaderId.From, "From", rawValue);

			// reformat it as non-international
			options.International = false;
			var result = Encoding.UTF8.GetString (Header.ReformatAddressHeader (ParserOptions.Default, options, "From", rawValue));
			//var result = Encoding.UTF8.GetString (header.GetRawValue (options));
			var expected = EncodeMailbox (options, "From: ", mailbox);

			Assert.That (result, Is.EqualTo (expected));
		}

		[Test]
		public void TestReformatInvalidAddressHeader ()
		{
			const string expected = "This is an invalid address header\r\n";
			var options = FormatOptions.Default.Clone ();
			options.NewLineFormat = NewLineFormat.Dos;
			options.International = true;

			var rawValue = Encoding.UTF8.GetBytes (expected);
			var header = new Header (ParserOptions.Default, HeaderId.From, "From", rawValue);

			// reformat it the way it would be reformatted by MimeMessage.WriteTo()
			var result = Encoding.UTF8.GetString (header.GetRawValue (options));

			Assert.That (result, Is.EqualTo (expected));
		}

		[Test]
		public void TestReformatReceived ()
		{
			const string received = " from Messages.8.5.N.CUILIB.3.45.SNAP.NOT.LINKED.greenbush.galaxy.sun4.41\r\n          via MS.5.6.greenbush.galaxy.sun4_41;\r\n          Fri, 12 Jun 1992 13:29:05 -0400 (EDT)";
			var options = FormatOptions.Default.Clone ();
			options.NewLineFormat = NewLineFormat.Dos;
			options.International = true;

			var rawValue = Encoding.UTF8.GetBytes (received);
			var header = new Header (ParserOptions.Default, HeaderId.Received, "Received", rawValue);

			// reformat it the way it would be reformatted by MimeMessage.WriteTo()
			var result = Encoding.UTF8.GetString (header.GetRawValue (options));

			Assert.That (result, Is.EqualTo (received));
		}

		[Test]
		public void TestReformatContentId ()
		{
			const string contentId = "\r\n\t<id@example.com>\r\n";
			var options = FormatOptions.Default.Clone ();
			options.NewLineFormat = NewLineFormat.Dos;
			options.International = true;

			var rawValue = Encoding.UTF8.GetBytes (contentId);
			var header = new Header (ParserOptions.Default, HeaderId.ContentId, "Content-Id", rawValue);

			// reformat it the way it would be reformatted by MimeMessage.WriteTo()
			var result = Encoding.UTF8.GetString (header.GetRawValue (options));

			Assert.That (result, Is.EqualTo (contentId));
		}

		[Test]
		public void TestReformatReferences ()
		{
			const string references = "\r\n\t<id1@example.com>\r\n\t<id2@example.com>\r\n\t<id3@example.com>\r\n";
			var options = FormatOptions.Default.Clone ();
			options.NewLineFormat = NewLineFormat.Dos;
			options.International = true;

			var rawValue = Encoding.UTF8.GetBytes (references);
			var header = new Header (ParserOptions.Default, HeaderId.References, "References", rawValue);

			// reformat it the way it would be reformatted by MimeMessage.WriteTo()
			var result = Encoding.UTF8.GetString (header.GetRawValue (options));

			Assert.That (result, Is.EqualTo (references));
		}

		[Test]
		public void TestReformatContentDisposition ()
		{
			const string contentDisposition = " attachment; filename*=gb18030''%B2%E2%CA%D4%CE%C4%B1%BE.txt\r\n";
			const string expected = " attachment; filename=\"测试文本.txt\"\r\n";
			var options = FormatOptions.Default.Clone ();
			options.NewLineFormat = NewLineFormat.Dos;
			options.International = true;

			var rawValue = Encoding.UTF8.GetBytes (contentDisposition);
			var header = new Header (ParserOptions.Default, HeaderId.ContentDisposition, "Content-Disposition", rawValue);

			// reformat it the way it would be reformatted by MimeMessage.WriteTo()
			var result = Encoding.UTF8.GetString (header.GetRawValue (options));

			Assert.That (result, Is.EqualTo (expected));
		}

		[Test]
		public void TestReformatInvalidContentDisposition ()
		{
			const string contentDisposition = " @!^($@*$&( @*$&@*#@OE UF Jfdfadsf adfsd\r\n";
			var options = FormatOptions.Default.Clone ();
			options.NewLineFormat = NewLineFormat.Dos;
			options.International = true;

			var rawValue = Encoding.UTF8.GetBytes (contentDisposition);
			var header = new Header (ParserOptions.Default, HeaderId.ContentDisposition, "Content-Disposition", rawValue);

			// reformat it the way it would be reformatted by MimeMessage.WriteTo()
			var result = Encoding.UTF8.GetString (header.GetRawValue (options));

			Assert.That (result, Is.EqualTo (contentDisposition));
		}

		[Test]
		public void TestReformatContentType ()
		{
			const string contentType = " text/plain; name*=gb18030''%B2%E2%CA%D4%CE%C4%B1%BE.txt\r\n";
			const string expected = " text/plain; name=\"测试文本.txt\"\r\n";
			var options = FormatOptions.Default.Clone ();
			options.NewLineFormat = NewLineFormat.Dos;
			options.International = true;

			var rawValue = Encoding.UTF8.GetBytes (contentType);
			var header = new Header (ParserOptions.Default, HeaderId.ContentType, "Content-Type", rawValue);

			// reformat it the way it would be reformatted by MimeMessage.WriteTo()
			var result = Encoding.UTF8.GetString (header.GetRawValue (options));

			Assert.That (result, Is.EqualTo (expected));
		}

		[Test]
		public void TestReformatInvalidContentType ()
		{
			const string contentType = " @!^($@*$&( @*$&@*#@OE UF Jfdfadsf adfsd\r\n";
			var options = FormatOptions.Default.Clone ();
			options.NewLineFormat = NewLineFormat.Dos;
			options.International = true;

			var rawValue = Encoding.UTF8.GetBytes (contentType);
			var header = new Header (ParserOptions.Default, HeaderId.ContentType, "Content-Type", rawValue);

			// reformat it the way it would be reformatted by MimeMessage.WriteTo()
			var result = Encoding.UTF8.GetString (header.GetRawValue (options));

			Assert.That (result, Is.EqualTo (contentType));
		}

		[Test]
		public void TestReformatAuthenticationResults ()
		{
			const string authenticationResults = " mx.google.com;\r\n       dkim=pass header.i=@example.com header.s=default header.b=sQFuh0qx;\r\n       spf=pass (google.com: domain of info@example.com designates 123.456.1.1 as permitted sender) smtp.mailfrom=info@example.com;\r\n       dmarc=pass (p=NONE sp=NONE dis=NONE) header.from=example.com\r\n";
			//const string expected = " mx.google.com;\r\n\tdkim=pass header.i=@example.com header.s=default header.b=sQFuh0qx; spf=pass\r\n\t(google.com: domain of info@example.com designates 123.456.1.1 as permitted sender)\r\n\tsmtp.mailfrom=info@example.com;\r\n\tdmarc=pass (p=NONE sp=NONE dis=NONE) header.from=example.com\r\n";
			var options = FormatOptions.Default.Clone ();
			options.NewLineFormat = NewLineFormat.Dos;
			options.International = true;

			var rawValue = Encoding.UTF8.GetBytes (authenticationResults);
			var header = new Header (ParserOptions.Default, HeaderId.AuthenticationResults, "Authentication-Results", rawValue);

			// reformat it the way it would be reformatted by MimeMessage.WriteTo()
			var result = Encoding.UTF8.GetString (header.GetRawValue (options));

			Assert.That (result, Is.EqualTo (authenticationResults));
		}

		[Test]
		public void TestReformatSubject ()
		{
			const string subject =  " I'm so happy! =?utf-8?b?5ZCN44GM44OJ44Oh44Kk44Oz?= I love MIME so\r\n much =?utf-8?b?4p2k77iP4oCN8J+UpSE=?= Isn't it great?\r\n";
			const string expected = " I'm so happy! 名がドメイン I love MIME so much ❤️‍🔥! Isn't it great?\r\n";
			var options = FormatOptions.Default.Clone ();
			options.NewLineFormat = NewLineFormat.Dos;
			options.International = true;

			var rawValue = Encoding.UTF8.GetBytes (subject);
			var header = new Header (ParserOptions.Default, HeaderId.Subject, "Subject", rawValue);

			// reformat it the way it would be reformatted by MimeMessage.WriteTo()
			var result = Encoding.UTF8.GetString (header.GetRawValue (options));

			Assert.That (result, Is.EqualTo (expected));
		}

		// Note: These examples come from rfc2369
		[TestCase (HeaderId.ListHelp, "<mailto:list@host.com?subject=help> (List Instructions)", " <mailto:list@host.com?subject=help> (List Instructions)\r\n")]
		[TestCase (HeaderId.ListHelp, "<mailto:list-manager@host.com?body=info>", " <mailto:list-manager@host.com?body=info>\r\n")]
		[TestCase (HeaderId.ListHelp, "<mailto:list-info@host.com> (Info about the list)", " <mailto:list-info@host.com> (Info about the list)\r\n")]
		[TestCase (HeaderId.ListHelp, "<http://www.host.com/list/>, <mailto:list-info@host.com>", " <http://www.host.com/list/>, <mailto:list-info@host.com>\r\n")]
		[TestCase (HeaderId.ListHelp, "<ftp://ftp.host.com/list.txt> (FTP), <mailto:list@host.com?subject=help>", " <ftp://ftp.host.com/list.txt> (FTP),\r\n <mailto:list@host.com?subject=help>\r\n")]
		[TestCase (HeaderId.ListUnsubscribe, "<mailto:list@host.com?subject=unsubscribe>", " <mailto:list@host.com?subject=unsubscribe>\r\n")]
		[TestCase (HeaderId.ListUnsubscribe, "(Use this command to get off the list) <mailto:list-manager@host.com?body=unsubscribe%20list>", " (Use this command to get off the list)\r\n <mailto:list-manager@host.com?body=unsubscribe%20list>\r\n")]
		[TestCase (HeaderId.ListUnsubscribe, "<mailto:list-off@host.com>", " <mailto:list-off@host.com>\r\n")]
		[TestCase (HeaderId.ListUnsubscribe, "<http://www.host.com/list.cgi?cmd=unsub&lst=list>, <mailto:list-request@host.com?subject=unsubscribe>", " <http://www.host.com/list.cgi?cmd=unsub&lst=list>,\r\n <mailto:list-request@host.com?subject=unsubscribe>\r\n")]
		[TestCase (HeaderId.ListSubscribe, "<mailto:list@host.com?subject=subscribe>", " <mailto:list@host.com?subject=subscribe>\r\n")]
		[TestCase (HeaderId.ListSubscribe, "<mailto:list-request@host.com?subject=subscribe>", " <mailto:list-request@host.com?subject=subscribe>\r\n")]
		[TestCase (HeaderId.ListSubscribe, "(Use this command to join the list) <mailto:list-manager@host.com?body=subscribe%20list>", " (Use this command to join the list)\r\n <mailto:list-manager@host.com?body=subscribe%20list>\r\n")]
		[TestCase (HeaderId.ListSubscribe, "<mailto:list-on@host.com>", " <mailto:list-on@host.com>\r\n")]
		[TestCase (HeaderId.ListSubscribe, "<http://www.host.com/list.cgi?cmd=sub&lst=list>, <mailto:list-manager@host.com?body=subscribe%20list>", " <http://www.host.com/list.cgi?cmd=sub&lst=list>,\r\n <mailto:list-manager@host.com?body=subscribe%20list>\r\n")]
		[TestCase (HeaderId.ListPost, "<mailto:list@host.com>", " <mailto:list@host.com>\r\n")]
		[TestCase (HeaderId.ListPost, "<mailto:moderator@host.com> (Postings are Moderated)", " <mailto:moderator@host.com> (Postings are Moderated)\r\n")]
		[TestCase (HeaderId.ListPost, "<mailto:moderator@host.com?subject=list%20posting>", " <mailto:moderator@host.com?subject=list%20posting>\r\n")]
		[TestCase (HeaderId.ListPost, "NO (posting not allowed on this list)", " NO (posting not allowed on this list)\r\n")]
		[TestCase (HeaderId.ListOwner, "<mailto:listmom@host.com> (Contact Person for Help)", " <mailto:listmom@host.com> (Contact Person for Help)\r\n")]
		[TestCase (HeaderId.ListOwner, "<mailto:grant@foo.bar> (Grant Neufeld)", " <mailto:grant@foo.bar> (Grant Neufeld)\r\n")]
		[TestCase (HeaderId.ListOwner, "<mailto:josh@foo.bar?Subject=list>", " <mailto:josh@foo.bar?Subject=list>\r\n")]
		[TestCase (HeaderId.ListArchive, "<mailto:archive@host.com?subject=index%20list>", " <mailto:archive@host.com?subject=index%20list>\r\n")]
		[TestCase (HeaderId.ListArchive, "<ftp://ftp.host.com/pub/list/archive/>", " <ftp://ftp.host.com/pub/list/archive/>\r\n")]
		[TestCase (HeaderId.ListArchive, "<http://www.host.com/list/archive/> (Web Archive)", " <http://www.host.com/list/archive/> (Web Archive)\r\n")]
		// The following examples are meant to test unicode comments
		[TestCase (HeaderId.ListHelp, "<mailto:list@host.com?subject=help> (목록 지침)", " <mailto:list@host.com?subject=help>\r\n (=?utf-8?b?66qp66GdIOyngOy5qA==?=)\r\n", " <mailto:list@host.com?subject=help> (목록 지침)\r\n")]
		[TestCase (HeaderId.ListUnsubscribe, "(이 명령을 사용하여 목록에서 구독을 취소합니다.) <mailto:list-manager@host.com?body=unsubscribe%20list>", "\r\n (=?utf-8?b?7J20IOuqheugueydhCDsgqzsmqntlZjsl6wg66qp66Gd7JeQ7ISc?=\r\n =?utf-8?b?IOq1rOuPheydhCDst6jshoztlanri4jri6Qu?=)\r\n <mailto:list-manager@host.com?body=unsubscribe%20list>\r\n", " (이 명령을 사용하여 목록에서 구독을 취소합니다.)\r\n <mailto:list-manager@host.com?body=unsubscribe%20list>\r\n")]
		[TestCase (HeaderId.ListSubscribe, "(이 명령을 사용하여 목록에 조인합니다.) <mailto:list-manager@host.com?body=subscribe%20list>", " (=?utf-8?b?7J20IOuqheugueydhCDsgqzsmqntlZjsl6wg66qp66Gd7JeQ?=\r\n =?utf-8?b?IOyhsOyduO2VqeuLiOuLpC4=?=)\r\n <mailto:list-manager@host.com?body=subscribe%20list>\r\n", " (이 명령을 사용하여 목록에 조인합니다.)\r\n <mailto:list-manager@host.com?body=subscribe%20list>\r\n")]
		[TestCase (HeaderId.ListPost, "NO (이 목록에 게시가 허용되지 않음)", " NO\r\n (=?utf-8?b?7J20IOuqqeuhneyXkCDqsozsi5zqsIAg7ZeI7Jqp65CY7KeAIOyViuydjA==?=)\r\n", " NO (이 목록에 게시가 허용되지 않음)\r\n")]
		// The following examples are specially crafted to hit various corner cases that the above cases do not hit
		[TestCase (HeaderId.ListPost, "(This long comment should force the 'NO' token onto the next line) NO <mailto:list-manager@host.com>", " (This long comment should force the 'NO' token onto the next line)\r\n NO <mailto:list-manager@host.com>\r\n", " (This long comment should force the 'NO' token onto the next line)\r\n NO <mailto:list-manager@host.com>\r\n")]
		[TestCase (HeaderId.ListHelp, "This is a super-califragilistic-expialidociously-looooooooooooooooooooooooong-word-token that will need to be broken up <mailto:list-manager@host.com?subject=help>", " This is a super-califragilistic-expialidociously-looooooooooooooooo\r\n oooooooong-word-token that will need to be broken up\r\n <mailto:list-manager@host.com?subject=help>\r\n")]
		public void TestEncodeListCommandHeader (HeaderId id, string value, string expected, string international = null)
		{
			var header = new Header (id, value);

			var result = Encoding.UTF8.GetString (header.RawValue);

			Assert.That (result, Is.EqualTo (expected.ReplaceLineEndings ()), "RawValue");

			var options = FormatOptions.Default.Clone ();
			options.NewLineFormat = NewLineFormat.Dos;
			options.International = false;

			result = Encoding.UTF8.GetString (header.GetRawValue (options));

			Assert.That (result, Is.EqualTo (expected.ReplaceLineEndings ()), "GetRawValue");

			options.International = true;

			result = Encoding.UTF8.GetString (header.GetRawValue (options));

			Assert.That (result, Is.EqualTo (international ?? expected), "GetRawValue International");
		}

		[Test]
		public void TestEncodeListCommandHeaderWithExtremelyLongUrl ()
		{
			const string value = "<https://www.some-link.com/query-params?abcd=efgh&this=is-very-long-string-which-should-not-be-Rfc2047-encoded-and-should-be-kept-the-way-it-is-by-default>";
			const string expected = "\r\n <https://www.some-link.com/query-params?abcd=efgh&this=is-very-long-string-which-should-not-be-Rfc2047-encoded-and-should-be-kept-the-way-it-is-by-default>\r\n";
			var header = new Header (HeaderId.ListUnsubscribe, value);

			var options = FormatOptions.Default.Clone ();
			options.NewLineFormat = NewLineFormat.Dos;
			options.International = false;

			var result = Encoding.UTF8.GetString (header.GetRawValue (options));

			Assert.That (result, Is.EqualTo (expected.ReplaceLineEndings ()));
		}

		[Test]
		public void TestEncodeListCommandHeaderWithLongWordAfterLongUrl ()
		{
			var length = FormatOptions.Default.MaxLineLength;
			var url = "<https://example.org/" + new string ('a', length) + ">";
			var word = new string ('b', length - 1);
			var newline = FormatOptions.Default.NewLine;
			var header = new Header (HeaderId.ListUnsubscribe, url + ", " + word + "end");

			Assert.That (Encoding.UTF8.GetString (header.RawValue), Is.EqualTo ($"{newline} {url},{newline} {word}{newline} end{newline}"));
		}

		[Test]
		public void TestEncodeListCommandHeaderWithOnlyWhiteSpace ()
		{
			var header = new Header (HeaderId.ListHelp, "   ");

			Assert.That (Encoding.UTF8.GetString (header.RawValue), Is.EqualTo (FormatOptions.Default.NewLine));
		}

		[Test]
		public void TestEncodeListCommandHeaderWithMalformedUrlAndComment ()
		{
			var url = new Header (HeaderId.ListHelp, "<unterminated");
			var comment = new Header (HeaderId.ListHelp, "(unterminated");

			Assert.That (Encoding.UTF8.GetString (url.RawValue), Is.EqualTo (" <unterminated" + FormatOptions.Default.NewLine));
			Assert.That (Encoding.UTF8.GetString (comment.RawValue), Is.EqualTo (" (unterminated" + FormatOptions.Default.NewLine));
		}

		[Test]
		public void TestEncodeDispositionNotificationOptions ()
		{
			const string value = "    signed-receipt-protocol=optional,pkcs7-signature;signed-receipt-micalg=optional,sha1,sha128,sha256";
			const string expected = " signed-receipt-protocol=optional,pkcs7-signature;\r\n\tsigned-receipt-micalg=optional,sha1,sha128,sha256\r\n";
			var header = new Header (HeaderId.DispositionNotificationOptions, value);

			var options = FormatOptions.Default.Clone ();
			options.NewLineFormat = NewLineFormat.Dos;
			options.International = false;

			var result = Encoding.UTF8.GetString (header.GetRawValue (options));

			Assert.That (result, Is.EqualTo (expected.ReplaceLineEndings ()));
		}

		[Test]
		public void TestReformatDispositionNotificationOptions ()
		{
			const string value = " signed-receipt-protocol=optional,pkcs7-signature;signed-receipt-micalg=optional,sha1,sha128,sha256\r\n";
			var options = FormatOptions.Default.Clone ();
			options.NewLineFormat = NewLineFormat.Dos;
			options.International = true;

			var rawValue = Encoding.UTF8.GetBytes (value);
			var header = new Header (ParserOptions.Default, HeaderId.DispositionNotificationOptions, "Disposition-Notification-Options", rawValue);

			// reformat it the way it would be reformatted by MimeMessage.WriteTo()
			var result = Encoding.UTF8.GetString (header.GetRawValue (options));

			Assert.That (result, Is.EqualTo (value));
		}

		[Test]
		public void TestSetValueCharset ()
		{
			var expected = " =?gb18030?b?suLK1M7Esb4=?=" + FormatOptions.Default.NewLine;
			var header = new Header ("Subject", "");

			header.SetValue ("GB18030", "测试文本");

			var raw = ByteArrayToString (header.RawValue);

			Assert.That (raw[raw.Length - 1], Is.EqualTo ('\n'), "The RawValue does not end with a new line.");
			Assert.That (raw, Is.EqualTo (expected), $"The encoded header does not match the expected value: {raw}");
		}
	}
}
