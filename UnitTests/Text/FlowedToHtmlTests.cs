//
// FlowedToHtmlTests.cs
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

using MimeKit.Text;

namespace UnitTests.Text {
	[TestFixture]
	public class FlowedToHtmlTests
	{
		[Test]
		public void TestArgumentExceptions ()
		{
			using var reader = new StringReader ("");
			using var writer = new StringWriter ();
			var converter = new FlowedToHtml ();

			Assert.Throws<ArgumentNullException> (() => converter.InputEncoding = null);
			Assert.Throws<ArgumentNullException> (() => converter.OutputEncoding = null);

			Assert.Throws<ArgumentOutOfRangeException> (() => converter.InputStreamBufferSize = -1);
			Assert.Throws<ArgumentOutOfRangeException> (() => converter.OutputStreamBufferSize = -1);

			Assert.Throws<ArgumentNullException> (() => converter.Convert (null));
			Assert.Throws<ArgumentNullException> (() => converter.Convert ((Stream) null, Stream.Null));
			Assert.Throws<ArgumentNullException> (() => converter.Convert (Stream.Null, (Stream) null));
			Assert.Throws<ArgumentNullException> (() => converter.Convert ((TextReader) null, Stream.Null));
			Assert.Throws<ArgumentNullException> (() => converter.Convert (Stream.Null, (TextWriter) null));
			Assert.Throws<ArgumentNullException> (() => converter.Convert ((TextReader) null, writer));
			Assert.Throws<ArgumentNullException> (() => converter.Convert (reader, (TextWriter) null));
			Assert.Throws<ArgumentNullException> (() => converter.Convert (reader, (Stream) null));
			Assert.Throws<ArgumentNullException> (() => converter.Convert ((Stream) null, writer));
			Assert.Throws<ArgumentNullException> (() => converter.Convert (reader, (TextWriter) null));
		}

		[Test]
		public void TestDefaultPropertyValues ()
		{
			var converter = new FlowedToHtml ();

			Assert.That (converter.DeleteSpace, Is.False, "DeleteSpace");
			Assert.That (converter.DetectEncodingFromByteOrderMark, Is.False, "DetectEncodingFromByteOrderMark");
			Assert.That (converter.Footer, Is.Null, "Footer");
			Assert.That (converter.FooterFormat, Is.EqualTo (HeaderFooterFormat.Text), "FooterFormat");
			Assert.That (converter.Header, Is.Null, "Header");
			Assert.That (converter.HeaderFormat, Is.EqualTo (HeaderFooterFormat.Text), "HeaderFormat");
			Assert.That (converter.HtmlTagCallback, Is.Null, "HtmlTagCallback");
			Assert.That (converter.InputEncoding, Is.EqualTo (Encoding.UTF8), "InputEncoding");
			Assert.That (converter.InputFormat, Is.EqualTo (TextFormat.Flowed), "InputFormat");
			Assert.That (converter.InputStreamBufferSize, Is.EqualTo (4096), "InputStreamBufferSize");
			Assert.That (converter.OutputEncoding, Is.EqualTo (Encoding.UTF8), "OutputEncoding");
			Assert.That (converter.OutputFormat, Is.EqualTo (TextFormat.Html), "OutputFormat");
			Assert.That (converter.OutputHtmlFragment, Is.False, "OutputHtmlFragment");
			Assert.That (converter.OutputStreamBufferSize, Is.EqualTo (4096), "OutputStreamBufferSize");
		}

		[Test]
		public void TestSimpleFlowedToHtml ()
		{
			string expected = "<p dir=\"auto\">This is some sample text that has been formatted " +
				"according to the format=flowed rules defined in rfc3676. " +
				"This text, once converted, should all be on a single line.</p>" + Environment.NewLine +
				"<br/>" + Environment.NewLine +
				"<br/>" + Environment.NewLine +
				"<br/>" + Environment.NewLine +
				"<br/>" + Environment.NewLine +
				"<p dir=\"auto\">And this line of text should be separate by 4 blank lines.</p>" + Environment.NewLine;
			string text = "This is some sample text that has been formatted " + Environment.NewLine +
				"according to the format=flowed rules defined in rfc3676. " + Environment.NewLine +
				"This text, once converted, should all be on a single line." + Environment.NewLine +
				Environment.NewLine +
				Environment.NewLine +
				Environment.NewLine +
				Environment.NewLine +
				"And this line of text should be separate by 4 blank lines." + Environment.NewLine;
			var converter = new FlowedToHtml { OutputHtmlFragment = true };
			var result = converter.Convert (text);

			Assert.That (result, Is.EqualTo (expected));
		}

		[Test]
		public void TestDirectionPerFlowedParagraph ()
		{
			var converter = new FlowedToHtml { OutputHtmlFragment = true };

			Assert.That (converter.Convert ("> \u05d0 \n> abc\n\nxyz"), Is.EqualTo (
				"<blockquote><p dir=\"auto\">&#1488; abc</p>" + Environment.NewLine + "</blockquote><br/>" + Environment.NewLine +
				"<p dir=\"auto\">xyz</p>" + Environment.NewLine));
		}

		[Test]
		public void TestIncreasingQuoteLevels ()
		{
			string expected = "<blockquote><p dir=\"auto\">Thou villainous ill-breeding spongy dizzy-eyed reeky elf-skinned pigeon-egg!</p>" + Environment.NewLine +
				"<blockquote><p dir=\"auto\">Thou artless swag-bellied milk-livered dismal-dreaming idle-headed scut!</p>" + Environment.NewLine +
				"<blockquote><p dir=\"auto\">Thou errant folly-fallen spleeny reeling-ripe unmuzzled ratsbane!</p>" + Environment.NewLine +
				"<blockquote><p dir=\"auto\">Henceforth, the coding style is to be strictly enforced, including the use of only upper case.</p>" + Environment.NewLine +
				"<blockquote><p dir=\"auto\">I&#39;ve noticed a lack of adherence to the coding styles, of late.</p>" + Environment.NewLine +
				"<blockquote><p dir=\"auto\">Any complaints?</p>" + Environment.NewLine +
				"</blockquote></blockquote></blockquote></blockquote></blockquote></blockquote>";
			string text = "> Thou villainous ill-breeding spongy dizzy-eyed " + Environment.NewLine +
				"> reeky elf-skinned pigeon-egg!" + Environment.NewLine +
				">> Thou artless swag-bellied milk-livered " + Environment.NewLine +
				">> dismal-dreaming idle-headed scut!" + Environment.NewLine +
				">>> Thou errant folly-fallen spleeny reeling-ripe " + Environment.NewLine +
				">>> unmuzzled ratsbane!" + Environment.NewLine +
				">>>> Henceforth, the coding style is to be strictly " + Environment.NewLine +
				">>>> enforced, including the use of only upper case." + Environment.NewLine +
				">>>>> I've noticed a lack of adherence to the coding " + Environment.NewLine +
				">>>>> styles, of late." + Environment.NewLine +
				">>>>>> Any complaints?" + Environment.NewLine;
			var converter = new FlowedToHtml { OutputHtmlFragment = true };
			var result = converter.Convert (text);

			Assert.That (result, Is.EqualTo (expected));
		}

		[Test]
		public void TestDecreasingQuoteLevels ()
		{
			string expected = "<blockquote><blockquote><blockquote><blockquote><blockquote><blockquote><p dir=\"auto\">Thou villainous ill-breeding spongy dizzy-eyed reeky elf-skinned pigeon-egg!</p>" + Environment.NewLine +
				"</blockquote><p dir=\"auto\">Thou artless swag-bellied milk-livered dismal-dreaming idle-headed scut!</p>" + Environment.NewLine +
				"</blockquote><p dir=\"auto\">Thou errant folly-fallen spleeny reeling-ripe unmuzzled ratsbane!</p>" + Environment.NewLine +
				"</blockquote><p dir=\"auto\">Henceforth, the coding style is to be strictly enforced, including the use of only upper case.</p>" + Environment.NewLine +
				"</blockquote><p dir=\"auto\">I&#39;ve noticed a lack of adherence to the coding styles, of late.</p>" + Environment.NewLine +
				"</blockquote><p dir=\"auto\">Any complaints?</p>" + Environment.NewLine +
				"</blockquote>";
			string text = ">>>>>> Thou villainous ill-breeding spongy dizzy-eyed " + Environment.NewLine +
				">>>>>> reeky elf-skinned pigeon-egg!" + Environment.NewLine +
				">>>>> Thou artless swag-bellied milk-livered " + Environment.NewLine +
				">>>>> dismal-dreaming idle-headed scut!" + Environment.NewLine +
				">>>> Thou errant folly-fallen spleeny reeling-ripe " + Environment.NewLine +
				">>>> unmuzzled ratsbane!" + Environment.NewLine +
				">>> Henceforth, the coding style is to be strictly " + Environment.NewLine +
				">>> enforced, including the use of only upper case." + Environment.NewLine +
				">> I've noticed a lack of adherence to the coding " + Environment.NewLine +
				">> styles, of late." + Environment.NewLine +
				"> Any complaints?" + Environment.NewLine;
			var converter = new FlowedToHtml { OutputHtmlFragment = true };
			var result = converter.Convert (text);

			Assert.That (result, Is.EqualTo (expected));
		}

		[Test]
		public void TestBrokenlyQuotedText ()
		{
			// Note: this is the brokenly quoted sample from rfc3676 at the end of section 4.5
			string expected = "<blockquote><p dir=\"auto\">Thou villainous ill-breeding spongy dizzy-eyed reeky elf-skinned pigeon-egg! </p>" + Environment.NewLine +
				"<blockquote><p dir=\"auto\">Thou artless swag-bellied milk-livered dismal-dreaming idle-headed scut!</p>" + Environment.NewLine +
				"<blockquote><p dir=\"auto\">Thou errant folly-fallen spleeny reeling-ripe unmuzzled ratsbane!</p>" + Environment.NewLine +
				"<blockquote><p dir=\"auto\">Henceforth, the coding style is to be strictly enforced, including the use of only upper case.</p>" + Environment.NewLine +
				"<blockquote><p dir=\"auto\">I&#39;ve noticed a lack of adherence to the coding styles, of late.</p>" + Environment.NewLine +
				"<blockquote><p dir=\"auto\">Any complaints?</p>" + Environment.NewLine +
				"</blockquote></blockquote></blockquote></blockquote></blockquote></blockquote>";
			string text = "> Thou villainous ill-breeding spongy dizzy-eyed " + Environment.NewLine +
				"> reeky elf-skinned pigeon-egg! " + Environment.NewLine +
				">> Thou artless swag-bellied milk-livered " + Environment.NewLine +
				">> dismal-dreaming idle-headed scut!" + Environment.NewLine +
				">>> Thou errant folly-fallen spleeny reeling-ripe " + Environment.NewLine +
				">>> unmuzzled ratsbane!" + Environment.NewLine +
				">>>> Henceforth, the coding style is to be strictly " + Environment.NewLine +
				">>>> enforced, including the use of only upper case." + Environment.NewLine +
				">>>>> I've noticed a lack of adherence to the coding " + Environment.NewLine +
				">>>>> styles, of late." + Environment.NewLine +
				">>>>>> Any complaints?" + Environment.NewLine;
			var converter = new FlowedToHtml { OutputHtmlFragment = true };
			var result = converter.Convert (text);

			Assert.That (result, Is.EqualTo (expected));
		}

		[Test]
		public void TestTextHeaderAndFooter ()
		{
			string expected = "<html><body><div dir=\"auto\">On &lt;date&gt;, so-and-so said:</div><blockquote><p dir=\"auto\">Thou villainous ill-breeding spongy dizzy-eyed reeky elf-skinned pigeon-egg!</p>" + Environment.NewLine +
				"<blockquote><p dir=\"auto\">Thou artless swag-bellied milk-livered dismal-dreaming idle-headed scut!</p>" + Environment.NewLine +
				"<blockquote><p dir=\"auto\">Thou errant folly-fallen spleeny reeling-ripe unmuzzled ratsbane!</p>" + Environment.NewLine +
				"<blockquote><p dir=\"auto\">Henceforth, the coding style is to be strictly enforced, including the use of only upper case.</p>" + Environment.NewLine +
				"<blockquote><p dir=\"auto\">I&#39;ve noticed a lack of adherence to the coding styles, of late.</p>" + Environment.NewLine +
				"<blockquote><p dir=\"auto\">Any complaints?</p>" + Environment.NewLine +
				"</blockquote></blockquote></blockquote></blockquote></blockquote></blockquote><div dir=\"auto\">Tha-tha-tha-tha that&#39;s all, folks!</div></body></html>";
			string text = "> Thou villainous ill-breeding spongy dizzy-eyed " + Environment.NewLine +
				"> reeky elf-skinned pigeon-egg!" + Environment.NewLine +
				">> Thou artless swag-bellied milk-livered " + Environment.NewLine +
				">> dismal-dreaming idle-headed scut!" + Environment.NewLine +
				">>> Thou errant folly-fallen spleeny reeling-ripe " + Environment.NewLine +
				">>> unmuzzled ratsbane!" + Environment.NewLine +
				">>>> Henceforth, the coding style is to be strictly " + Environment.NewLine +
				">>>> enforced, including the use of only upper case." + Environment.NewLine +
				">>>>> I've noticed a lack of adherence to the coding " + Environment.NewLine +
				">>>>> styles, of late." + Environment.NewLine +
				">>>>>> Any complaints?" + Environment.NewLine;
			var converter = new FlowedToHtml {
				Header = "On <date>, so-and-so said:" + Environment.NewLine,
				HeaderFormat = HeaderFooterFormat.Text,
				Footer = "Tha-tha-tha-tha that's all, folks!" + Environment.NewLine,
				FooterFormat = HeaderFooterFormat.Text,
				HtmlTagCallback = null
			};
			var result = converter.Convert (text);

			Assert.That (result, Is.EqualTo (expected));
		}

		[Test]
		public void TestSimpleFlowedWithUrlsToHtml ()
		{
			string expected = "<p dir=\"auto\">Check out <a href=\"http://www.xamarin.com\">http://www.xamarin.com</a> - it&#39;s amazing!</p>" + Environment.NewLine;
			string text = "Check out http://www.xamarin.com - it's amazing!" + Environment.NewLine;
			var converter = new FlowedToHtml { Header = null, Footer = null, OutputHtmlFragment = true };
			var result = converter.Convert (text);

			Assert.That (result, Is.EqualTo (expected));
		}

		[TestCaseSource (typeof (UrlScannerTests), nameof (UrlScannerTests.UrlRenderingCases))]
		public void TestUrlScannerFixesToHtml (string text, string expected)
		{
			var converter = new FlowedToHtml { OutputHtmlFragment = true };

			Assert.That (converter.Convert (text + "\n"), Is.EqualTo ("<p dir=\"auto\">" + expected + "</p>" + Environment.NewLine));
			Assert.That (converter.Convert ("> " + text + "\nnext\n"),
				Is.EqualTo ("<blockquote><p dir=\"auto\">" + expected + "</p>" + Environment.NewLine +
					"</blockquote><p dir=\"auto\">next</p>" + Environment.NewLine));
		}

		// Tests fix for issue #1130
		[Test]
		public void TestFlowedTextEndingWithSpace ()
		{
			string expected = "<p dir=\"auto\">We should have access, and apparently did a few months ago, but now there isa &quot;You do not currently have access to this content.&quot; at the bottom of therecord</p>" + Environment.NewLine +
				"<br/>" + Environment.NewLine +
				"<p dir=\"auto\">The URL in question URL:</p>" + Environment.NewLine +
				"<p dir=\"auto\"><a href=\"https://example.com/\">https://example.com/</a></p>" + Environment.NewLine;
			string text = "We should have access, and apparently did a few months ago, but now there is " + Environment.NewLine +
				"a \"You do not currently have access to this content.\" at the bottom of the " + Environment.NewLine +
				"record" + Environment.NewLine +
				Environment.NewLine +
				"The URL in question URL:" + Environment.NewLine +
				"https://example.com/ ";
			var converter = new FlowedToHtml { DeleteSpace = true, OutputHtmlFragment = true };
			var result = converter.Convert (text);

			Assert.That (result, Is.EqualTo (expected));
		}

		// The end tags of the blockquotes that were still open at the end of the text used to be written even if
		// the HtmlTagCallback deleted them.
		[Test]
		public void TestDeleteBlockQuoteEndTagsAtEndOfText ()
		{
			string expected = "<p dir=\"auto\">a</p>" + Environment.NewLine + "<p dir=\"auto\">b</p>" + Environment.NewLine;
			string text = "> a" + Environment.NewLine + ">> b";
			var converter = new FlowedToHtml {
				OutputHtmlFragment = true,
				HtmlTagCallback = (ctx, htmlWriter) => {
					if (ctx.TagId == HtmlTagId.BlockQuote) {
						ctx.DeleteTag = true;
						ctx.DeleteEndTag = true;
						return;
					}

					ctx.WriteTag (htmlWriter, true);
				}
			};
			var result = converter.Convert (text);

			Assert.That (result, Is.EqualTo (expected));
		}

		// The HtmlTagCallback used to be invoked for (and write) the blockquotes nested inside of a blockquote
		// whose inner content was suppressed.
		[TestCase (true)]
		[TestCase (false)]
		public void TestSuppressBlockQuoteInnerContent (bool closeQuotes)
		{
			string expected = "<blockquote></blockquote><p dir=\"auto\">c</p>" + Environment.NewLine + "<blockquote></blockquote>";
			string text = "> a" + Environment.NewLine +
				">> b" + Environment.NewLine +
				">>> b" + Environment.NewLine +
				"c" + Environment.NewLine +
				">> d" + Environment.NewLine +
				">>> e" + (closeQuotes ? Environment.NewLine + "f" : string.Empty);
			int invoked = 0;
			var converter = new FlowedToHtml {
				OutputHtmlFragment = true,
				HtmlTagCallback = (ctx, htmlWriter) => {
					if (ctx.TagId == HtmlTagId.BlockQuote && !ctx.IsEndTag) {
						ctx.SuppressInnerContent = true;
						invoked++;
					}

					ctx.WriteTag (htmlWriter, true);
				}
			};
			var result = converter.Convert (text);

			Assert.That (result, Is.EqualTo (closeQuotes ? expected + "<p dir=\"auto\">f</p>" + Environment.NewLine : expected));
			Assert.That (invoked, Is.EqualTo (2));
		}
	}
}
