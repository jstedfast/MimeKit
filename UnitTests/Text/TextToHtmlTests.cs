//
// TextToHtmlTests.cs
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

using MimeKit.Encodings;
using MimeKit.Text;

namespace UnitTests.Text {
	[TestFixture]
	public class TextToHtmlTests
	{
		[Test]
		public void TestArgumentExceptions ()
		{
			using var reader = new StringReader ("");
			using var writer = new StringWriter ();
			var converter = new TextToHtml ();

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
			var converter = new TextToHtml ();

			Assert.That (converter.DetectEncodingFromByteOrderMark, Is.False, "DetectEncodingFromByteOrderMark");
			Assert.That (converter.Footer, Is.Null, "Footer");
			Assert.That (converter.FooterFormat, Is.EqualTo (HeaderFooterFormat.Text), "FooterFormat");
			Assert.That (converter.Header, Is.Null, "Header");
			Assert.That (converter.HeaderFormat, Is.EqualTo (HeaderFooterFormat.Text), "HeaderFormat");
			Assert.That (converter.HtmlTagCallback, Is.Null, "HtmlTagCallback");
			Assert.That (converter.InputEncoding, Is.EqualTo (Encoding.UTF8), "InputEncoding");
			Assert.That (converter.InputFormat, Is.EqualTo (TextFormat.Text), "InputFormat");
			Assert.That (converter.InputStreamBufferSize, Is.EqualTo (4096), "InputStreamBufferSize");
			Assert.That (converter.OutputEncoding, Is.EqualTo (Encoding.UTF8), "OutputEncoding");
			Assert.That (converter.OutputFormat, Is.EqualTo (TextFormat.Html), "OutputFormat");
			Assert.That (converter.OutputHtmlFragment, Is.False, "OutputHtmlFragment");
			Assert.That (converter.OutputStreamBufferSize, Is.EqualTo (4096), "OutputStreamBufferSize");
		}

		[Test]
		public void TestOutputHtmlFragment ()
		{
			const string input = "This is the html body";
			const string expected = "<html><body><div dir=\"auto\">This is the html body</div></body></html>";
			const string expected2 = "<div dir=\"auto\">This is the html body</div>";
			var converter = new TextToHtml ();
			string result;

			result = converter.Convert (input);
			Assert.That (result, Is.EqualTo (expected));

			converter.OutputHtmlFragment = true;
			result = converter.Convert (input);
			Assert.That (result, Is.EqualTo (expected2));
		}

		[Test]
		public void TestHeaderFooter ()
		{
			const string input = "This is the html body";
			const string header = "This is the header";
			const string footer = "This is the footer";
			var expected = $"<html><body><div dir=\"auto\">{header}</div><div dir=\"auto\">{input}</div><div dir=\"auto\">{footer}</div></body></html>";
			var converter = new TextToHtml {
				HeaderFormat = HeaderFooterFormat.Text,
				Header = header,
				FooterFormat = HeaderFooterFormat.Text,
				Footer = footer
			};

			var result = converter.Convert (input);
			Assert.That (result, Is.EqualTo (expected));
		}

		[Test]
		public void TestLineDirectionAndBlankLines ()
		{
			var converter = new TextToHtml { OutputHtmlFragment = true };

			Assert.That (converter.Convert ("one\n\n> \u05d0\n>\nlast"),
				Is.EqualTo ("<div dir=\"auto\">one</div><br/><blockquote><div dir=\"auto\">&#1488;</div><br/></blockquote><div dir=\"auto\">last</div>"));
		}

		[Test]
		public void TestPreserveWhitespace ()
		{
			const string text = "  one  two words \n\t\n ";
			var converter = new TextToHtml { OutputHtmlFragment = true };

			Assert.That (converter.Convert (text), Is.EqualTo ("<div dir=\"auto\">  one  two words </div><div dir=\"auto\">\t</div><div dir=\"auto\"> </div>"));

			converter.PreserveWhitespace = true;
			Assert.That (converter.Convert (text), Is.EqualTo ("<div dir=\"auto\">&#160; one &#160;two words&#160;</div>" +
				"<div dir=\"auto\">&#160;&#160;&#160;&#160;</div><div dir=\"auto\">&#160;</div>"));
		}

		[Test]
		public void TestPreserveWhitespaceInLinkText ()
		{
			var converter = new TextToHtml { OutputHtmlFragment = true, PreserveWhitespace = true };

			Assert.That (converter.Convert ("Email \"two  words\"@example.org now"), Is.EqualTo (
				"<div dir=\"auto\">Email <a href=\"mailto:&quot;two  words&quot;@example.org\">&quot;two &#160;words&quot;@example.org</a> now</div>"));
		}

		[Test]
		public void TestPreserveWhitespaceInHeaderAndFooter ()
		{
			var converter = new TextToHtml { OutputHtmlFragment = true, PreserveWhitespace = true, Header = " header", Footer = "footer " };

			Assert.That (converter.Convert (""), Is.EqualTo ("<div dir=\"auto\">&#160;header</div><div dir=\"auto\">footer&#160;</div>"));

			converter.HeaderFormat = converter.FooterFormat = HeaderFooterFormat.Html;
			Assert.That (converter.Convert (""), Is.EqualTo (" headerfooter "));
		}

		[TestCase (true)]
		[TestCase (false)]
		public void TestLineCallback (bool deleteEndTag)
		{
			int endTags = 0;
			var converter = new TextToHtml {
				OutputHtmlFragment = true,
				HtmlTagCallback = (ctx, writer) => {
					Assert.That (ctx.TagId, Is.EqualTo (HtmlTagId.Div));
					if (ctx.IsEndTag) {
						endTags++;
					} else {
						Assert.That (ctx.Attributes[0].Id, Is.EqualTo (HtmlAttributeId.Dir));
						Assert.That (ctx.Attributes[0].Value, Is.EqualTo ("auto"));
						ctx.SuppressInnerContent = true;
						ctx.InvokeCallbackForEndTag = true;
						ctx.DeleteEndTag = deleteEndTag;
					}

					ctx.WriteTag (writer, true);
				}
			};

			Assert.That (converter.Convert ("See https://example.org"), Is.EqualTo (deleteEndTag ? "<div dir=\"auto\">" : "<div dir=\"auto\"></div>"));
			Assert.That (endTags, Is.EqualTo (deleteEndTag ? 0 : 1));
		}

		[Test]
		public void TestEmoji ()
		{
			var expected = "<html><body><div dir=\"auto\">&#128561;</div></body></html>";
			var buffer = Encoding.ASCII.GetBytes ("=F0=9F=98=B1");
			var decoder = new QuotedPrintableDecoder ();
			var length = decoder.EstimateOutputLength (buffer.Length);
			var decoded = new byte[length];
			var n = decoder.Decode (buffer, 0, buffer.Length, decoded);
			var emoji = Encoding.UTF8.GetString (decoded, 0, n);
			var converter = new TextToHtml ();
			var result = converter.Convert (emoji);

			Assert.That (result, Is.EqualTo (expected));
		}

		[Test]
		public void TestIncreasingQuoteLevels ()
		{
			string expected = "<blockquote><div dir=\"auto\">Thou villainous ill-breeding spongy dizzy-eyed reeky elf-skinned pigeon-egg!</div>" +
				"<blockquote><div dir=\"auto\">Thou artless swag-bellied milk-livered dismal-dreaming idle-headed scut!</div>" +
				"<blockquote><div dir=\"auto\">Thou errant folly-fallen spleeny reeling-ripe unmuzzled ratsbane!</div>" +
				"<blockquote><div dir=\"auto\">Henceforth, the coding style is to be strictly enforced, including the use of only upper case.</div>" +
				"<blockquote><div dir=\"auto\">I&#39;ve noticed a lack of adherence to the coding styles, of late.</div>" +
				"<blockquote><div dir=\"auto\">Any complaints?</div>" +
				"</blockquote></blockquote></blockquote></blockquote></blockquote></blockquote>";
			string text = "> Thou villainous ill-breeding spongy dizzy-eyed reeky elf-skinned pigeon-egg!" + Environment.NewLine +
				">> Thou artless swag-bellied milk-livered dismal-dreaming idle-headed scut!" + Environment.NewLine +
				">>> Thou errant folly-fallen spleeny reeling-ripe unmuzzled ratsbane!" + Environment.NewLine +
				">>>> Henceforth, the coding style is to be strictly enforced, including the use of only upper case." + Environment.NewLine +
				">>>>> I've noticed a lack of adherence to the coding styles, of late." + Environment.NewLine +
				">>>>>> Any complaints?" + Environment.NewLine;
			var converter = new TextToHtml { OutputHtmlFragment = true };
			var result = converter.Convert (text);

			Assert.That (result, Is.EqualTo (expected));
		}

		[Test]
		public void TestIncreasingQuoteLevelsNoNewLineAtEndOfText ()
		{
			string expected = "<blockquote><div dir=\"auto\">Thou villainous ill-breeding spongy dizzy-eyed reeky elf-skinned pigeon-egg!</div>" +
				"<blockquote><div dir=\"auto\">Thou artless swag-bellied milk-livered dismal-dreaming idle-headed scut!</div>" +
				"<blockquote><div dir=\"auto\">Thou errant folly-fallen spleeny reeling-ripe unmuzzled ratsbane!</div>" +
				"<blockquote><div dir=\"auto\">Henceforth, the coding style is to be strictly enforced, including the use of only upper case.</div>" +
				"<blockquote><div dir=\"auto\">I&#39;ve noticed a lack of adherence to the coding styles, of late.</div>" +
				"<blockquote><div dir=\"auto\">Any complaints?</div>" +
				"</blockquote></blockquote></blockquote></blockquote></blockquote></blockquote>";
			string text = "> Thou villainous ill-breeding spongy dizzy-eyed reeky elf-skinned pigeon-egg!" + Environment.NewLine +
				">> Thou artless swag-bellied milk-livered dismal-dreaming idle-headed scut!" + Environment.NewLine +
				">>> Thou errant folly-fallen spleeny reeling-ripe unmuzzled ratsbane!" + Environment.NewLine +
				">>>> Henceforth, the coding style is to be strictly enforced, including the use of only upper case." + Environment.NewLine +
				">>>>> I've noticed a lack of adherence to the coding styles, of late." + Environment.NewLine +
				">>>>>> Any complaints?";
			var converter = new TextToHtml { OutputHtmlFragment = true };
			var result = converter.Convert (text);

			Assert.That (result, Is.EqualTo (expected));
		}

		[Test]
		public void TestDecreasingQuoteLevels ()
		{
			string expected = "<blockquote><blockquote><blockquote><blockquote><blockquote><blockquote><div dir=\"auto\">Thou villainous ill-breeding spongy dizzy-eyed reeky elf-skinned pigeon-egg!</div>" +
				"</blockquote><div dir=\"auto\">Thou artless swag-bellied milk-livered dismal-dreaming idle-headed scut!</div>" +
				"</blockquote><div dir=\"auto\">Thou errant folly-fallen spleeny reeling-ripe unmuzzled ratsbane!</div>" +
				"</blockquote><div dir=\"auto\">Henceforth, the coding style is to be strictly enforced, including the use of only upper case.</div>" +
				"</blockquote><div dir=\"auto\">I&#39;ve noticed a lack of adherence to the coding styles, of late.</div>" +
				"</blockquote><div dir=\"auto\">Any complaints?</div>" +
				"</blockquote>";
			string text = ">>>>>> Thou villainous ill-breeding spongy dizzy-eyed reeky elf-skinned pigeon-egg!" + Environment.NewLine +
				">>>>> Thou artless swag-bellied milk-livered dismal-dreaming idle-headed scut!" + Environment.NewLine +
				">>>> Thou errant folly-fallen spleeny reeling-ripe unmuzzled ratsbane!" + Environment.NewLine +
				">>> Henceforth, the coding style is to be strictly enforced, including the use of only upper case." + Environment.NewLine +
				">> I've noticed a lack of adherence to the coding styles, of late." + Environment.NewLine +
				"> Any complaints?" + Environment.NewLine;
			var converter = new TextToHtml { OutputHtmlFragment = true };
			var result = converter.Convert (text);

			Assert.That (result, Is.EqualTo (expected));
		}

		[Test]
		public void TestSimpleTextToHtml ()
		{
			const string expected = "<div dir=\"auto\">This is some sample text. This is line #1.</div>" +
				"<div dir=\"auto\">This is line #2.</div>" +
				"<div dir=\"auto\">And this is line #3.</div>";
			string text = "This is some sample text. This is line #1." + Environment.NewLine +
				"This is line #2." + Environment.NewLine +
				"And this is line #3." + Environment.NewLine;
			var converter = new TextToHtml { OutputHtmlFragment = true };
			var result = converter.Convert (text);

			Assert.That (result, Is.EqualTo (expected));
		}

		[Test]
		public void TestSimpleTextWithUrlsToHtml ()
		{
			const string expected = "<div dir=\"auto\">Check out <a href=\"http://www.xamarin.com\">http://www.xamarin.com</a> - it&#39;s amazing!</div>";
			string text = "Check out http://www.xamarin.com - it's amazing!" + Environment.NewLine;
			var converter = new TextToHtml { OutputHtmlFragment = true };
			var result = converter.Convert (text);

			Assert.That (result, Is.EqualTo (expected));
		}

		[Test]
		public void TestUrlsAfterInvalidUrlCandidateToHtml ()
		{
			const string expected = "<div dir=\"auto\">Email me @ home or visit <a href=\"http://www.example.com\">http://www.example.com</a> or <a href=\"mailto:me@example.com\">me@example.com</a></div>";
			string text = "Email me @ home or visit http://www.example.com or me@example.com" + Environment.NewLine;
			var converter = new TextToHtml { OutputHtmlFragment = true };
			var result = converter.Convert (text);

			Assert.That (result, Is.EqualTo (expected));
		}

		[Test]
		public void TestUrlsExcludeInvisibleCharactersToHtml ()
		{
			const string expected = "<div dir=\"auto\"><a href=\"http://example.com/\">http://example.com/</a>&#8238;gpj.exe</div>";
			string text = "http://example.com/\u202Egpj.exe" + Environment.NewLine;
			var converter = new TextToHtml { OutputHtmlFragment = true };
			var result = converter.Convert (text);

			Assert.That (result, Is.EqualTo (expected));
		}

		[TestCaseSource (typeof (UrlScannerTests), nameof (UrlScannerTests.UrlRenderingCases))]
		public void TestUrlScannerFixesToHtml (string text, string expected)
		{
			var converter = new TextToHtml { OutputHtmlFragment = true };

			Assert.That (converter.Convert (text + "\n"), Is.EqualTo ("<div dir=\"auto\">" + expected + "</div>"));
			Assert.That (converter.Convert ("> " + text + "\nnext\n"),
				Is.EqualTo ("<blockquote><div dir=\"auto\">" + expected + "</div></blockquote><div dir=\"auto\">next</div>"));
		}

		// The end tags of the blockquotes that were still open at the end of the text used to be written even if
		// the HtmlTagCallback deleted them.
		[Test]
		public void TestDeleteBlockQuoteEndTagsAtEndOfText ()
		{
			const string expected = "<div dir=\"auto\">a</div><div dir=\"auto\">b</div>";
			string text = "> a" + Environment.NewLine + ">> b";
			var converter = new TextToHtml {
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
			const string expected = "<blockquote></blockquote><div dir=\"auto\">c</div><blockquote></blockquote>";
			string text = "> a" + Environment.NewLine +
				">> b" + Environment.NewLine +
				">>> b" + Environment.NewLine +
				"c" + Environment.NewLine +
				">> d" + Environment.NewLine +
				">>> e" + (closeQuotes ? Environment.NewLine + "f" : string.Empty);
			int invoked = 0;
			var converter = new TextToHtml {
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

			Assert.That (result, Is.EqualTo (closeQuotes ? expected + "<div dir=\"auto\">f</div>" : expected));
			Assert.That (invoked, Is.EqualTo (2));
		}
	}
}
