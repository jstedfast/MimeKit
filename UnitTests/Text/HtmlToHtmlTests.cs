//
// HtmlToHtmlTests.cs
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
	public class HtmlToHtmlTests
	{
		[Test]
		public void TestArgumentExceptions ()
		{
			using var reader = new StringReader ("");
			using var writer = new StringWriter ();
			var converter = new HtmlToHtml ();

			Assert.Throws<ArgumentNullException> (() => converter.InputEncoding = null);
			Assert.Throws<ArgumentNullException> (() => converter.OutputEncoding = null);

			Assert.Throws<ArgumentOutOfRangeException> (() => converter.InputStreamBufferSize = -1);
			Assert.Throws<ArgumentOutOfRangeException> (() => converter.OutputStreamBufferSize = -1);
			Assert.Throws<ArgumentOutOfRangeException> (() => converter.MaxElementDepth = 0);
			Assert.Throws<ArgumentNullException> (() => converter.ComplianceOptions = null);
			Assert.Throws<ArgumentOutOfRangeException> (() => converter.NoScriptHandling = (HtmlNoScriptHandling) (-1));
			Assert.Throws<ArgumentOutOfRangeException> (() => converter.NoScriptHandling = (HtmlNoScriptHandling) 3);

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
			var converter = new HtmlToHtml ();

			Assert.That (converter.DetectEncodingFromByteOrderMark, Is.False, "DetectEncodingFromByteOrderMark");
			Assert.That (converter.FilterComments, Is.False, "FilterComments");
			Assert.That (converter.Footer, Is.Null, "Footer");
			Assert.That (converter.FooterFormat, Is.EqualTo (HeaderFooterFormat.Text), "FooterFormat");
			Assert.That (converter.Header, Is.Null, "Header");
			Assert.That (converter.HeaderFormat, Is.EqualTo (HeaderFooterFormat.Text), "HeaderFormat");
			Assert.That (converter.HtmlTagCallback, Is.Null, "HtmlTagCallback");
			Assert.That (converter.InputEncoding, Is.EqualTo (Encoding.UTF8), "InputEncoding");
			Assert.That (converter.InputFormat, Is.EqualTo (TextFormat.Html), "InputFormat");
			Assert.That (converter.InputStreamBufferSize, Is.EqualTo (4096), "InputStreamBufferSize");
			Assert.That (converter.MaxElementDepth, Is.EqualTo (4096), "MaxElementDepth");
			Assert.That (converter.NoScriptHandling, Is.EqualTo (HtmlNoScriptHandling.Unwrap), "NoScriptHandling");
			Assert.That (converter.OutputEncoding, Is.EqualTo (Encoding.UTF8), "OutputEncoding");
			Assert.That (converter.OutputFormat, Is.EqualTo (TextFormat.Html), "OutputFormat");
			Assert.That (converter.OutputStreamBufferSize, Is.EqualTo (4096), "OutputStreamBufferSize");
		}

		[TestCase ("<math><mtext>", "</mtext></math>")]
		[TestCase ("<svg><text>", "</text></svg>")]
		public void TestCDataWrittenAsText (string start, string end)
		{
			var converter = new HtmlToHtml ();
			var output = converter.Convert (start + "<![CDATA[<h5> &amp;]]>" + end);

			Assert.That (output, Is.EqualTo (start + "&lt;h5&gt; &amp;amp;" + end));
			Assert.That (converter.Convert (output), Is.EqualTo (output));
		}

		[TestCase ("\u008dAPPLICATION/XHTML+XML", TestName = "TestAnnotationXmlEncodingWithLeadingControl")]
		[TestCase ("text/\u0019html", TestName = "TestAnnotationXmlEncodingWithEmbeddedControl")]
		public void TestAnnotationXmlEncodingWithControlCharacter (string encoding)
		{
			var converter = new HtmlToHtml ();
			var output = converter.Convert ("<math><annotation-xml encoding=\"" + encoding + "\"><style><foo></foo></style></annotation-xml></math>");
			var tags = new List<string> ();

			converter.HtmlTagCallback = (ctx, writer) => {
				if (!ctx.IsEndTag)
					tags.Add (ctx.TagName);
				ctx.WriteTag (writer, true);
			};

			Assert.That (converter.Convert (output), Is.EqualTo (output));
			Assert.That (tags, Is.EqualTo (new [] { "math", "annotation-xml", "style", "foo" }));
		}

		[Test]
		public void TestFormattingPrototypeFallback ([Values (HtmlNoScriptHandling.ScriptingDisabled, HtmlNoScriptHandling.ScriptingEnabled)] HtmlNoScriptHandling mode)
		{
			const string tail = "<p>footer</p>";
			const string prefix = "<font><p><custom-note></font>";
			var converter = new HtmlToHtml { EnableFormattingRecovery = true, NoScriptHandling = mode };
			Assert.That (converter.Convert (prefix + tail), Does.EndWith (HtmlUtils.HtmlEncode (tail)));
			converter.LimitExceededBehavior = HtmlLimitExceededBehavior.Throw;
			Assert.Throws<FormatException> (() => converter.Convert (prefix + tail));
			Assert.That (converter.Convert ("<font><p>one</font> two</p>"), Does.Contain (" two</p>"));
		}

		[Test]
		public void TestDepthLimitBehavior ()
		{
			var converter = new HtmlToHtml { MaxElementDepth = 1 };
			const string prefix = "<div><span>";
			var tail = new string ('x', 4095) + "\U0001F600\0<em>&";

			Assert.That (converter.Convert (prefix + tail), Is.EqualTo (prefix + HtmlUtils.HtmlEncode (tail.Replace ('\0', '\uFFFD'))));

			converter.LimitExceededBehavior = HtmlLimitExceededBehavior.Throw;
			Assert.Throws<FormatException> (() => converter.Convert (prefix + tail));
			Assert.That (converter.Convert ("<div>ok</div>"), Is.EqualTo ("<div>ok</div>"));
		}

		[Test]
		public void TestDepthLimitDuringFormattingEndTag (
			[Values ("</b>", "</B a='x'>", "</b/>")] string endTag,
			[Values (false, true)] bool chunked, [Values (false, true)] bool callback)
		{
			const string prefix = "<b><b><div><svg><x>";
			var input = prefix + endTag + "<img src=x>";
			var expected = prefix + HtmlUtils.HtmlEncode (endTag + "<img src=x>");
			var converter = new HtmlToHtml { MaxElementDepth = 4 };
			using var stream = new IO.ChunkedReadStream (Encoding.UTF8.GetBytes (input), chunked ? 1 : 4096);
			using var writer = new StringWriter ();
			var tags = new List<string> ();

			if (callback) {
				converter.HtmlTagCallback = (ctx, htmlWriter) => {
					tags.Add (ctx.IsEndTag ? "/" + ctx.TagName : ctx.TagName);
					ctx.WriteTag (htmlWriter, true);
				};
			}

			converter.Convert (stream, writer);

			Assert.That (writer.ToString (), Is.EqualTo (expected));
			if (callback)
				Assert.That (tags, Is.EqualTo (new[] { "b", "b", "div", "svg", "x" }));
			converter.MaxElementDepth = 4096;
			Assert.That (converter.Convert (expected), Is.EqualTo (expected), "Convert again");

			converter.MaxElementDepth = 4;
			converter.LimitExceededBehavior = HtmlLimitExceededBehavior.Throw;
			Assert.Throws<FormatException> (() => converter.Convert (input));
		}

		void ReplaceUrlsWithFileNames (HtmlTagContext ctx, HtmlWriter htmlWriter)
		{
			if (ctx.TagId == HtmlTagId.Image) {
				htmlWriter.WriteEmptyElementTag (ctx.TagName);
				ctx.DeleteEndTag = true;

				for (int i = 0; i < ctx.Attributes.Count; i++) {
					var attr = ctx.Attributes[i];

					if (attr.Id == HtmlAttributeId.Src) {
						var fileName = Path.GetFileName (attr.Value);
						htmlWriter.WriteAttributeName (attr.Name);
						htmlWriter.WriteAttributeValue (fileName);
					} else {
						htmlWriter.WriteAttribute (attr);
					}
				}
			} else {
				ctx.WriteTag (htmlWriter, true);
			}
		}

		[Test]
		public void TestSimpleHtmlToHtml ()
		{
			string expected = File.ReadAllText (Path.Combine (TestHelper.ProjectDir, "TestData", "html", "xamarin3.xhtml"));
			string text = File.ReadAllText (Path.Combine (TestHelper.ProjectDir, "TestData", "html", "xamarin3.html"));
			var converter = new HtmlToHtml { Header = null, Footer = null, HtmlTagCallback = ReplaceUrlsWithFileNames };
			var result = converter.Convert (text);

			Assert.That (converter.InputFormat, Is.EqualTo (TextFormat.Html), "InputFormat");
			Assert.That (converter.OutputFormat, Is.EqualTo (TextFormat.Html), "OutputFormat");
			Assert.That (result, Is.EqualTo (expected));
		}

		[TestCase ("foo<img src=x onerror=alert(1)", "foo")]
		[TestCase ("foo <a href=\"javascript:alert(1)", "foo ")]
		[TestCase ("foo<div class=x ", "foo")]
		[TestCase ("foo</div", "foo")]
		[TestCase ("foo</div x", "foo")]
		[TestCase ("foo<", "foo&lt;")]
		[TestCase ("foo</", "foo&lt;/")]
		public void TestTruncatedTagsAreDropped (string html, string expected)
		{
			// A tag that is cut off by the end of the input never reaches the HtmlTagCallback, so it must not be
			// written as-is or it could be completed by whatever markup the output is later combined with.
			var converter = new HtmlToHtml { Header = null, Footer = null };
			var result = converter.Convert (html);

			Assert.That (result, Is.EqualTo (expected));
		}

		[TestCase ("<!DOCTYPE html><html><head><title>t</title><style>p{}</style></head><body><p>x<br/></p></body></html>", "<p>x<br/></p>")]
		[TestCase ("<html><body/><body>x</body></html>", "x")]
		[TestCase ("<head><meta charset=utf-8></head>x</body></html><p>y</p>", "x<p>y</p>")]
		[TestCase ("<p>no structure</p>", "<p>no structure</p>")]
		public void TestOutputHtmlFragment (string html, string expected)
		{
			var tags = new List<string> ();
			var converter = new HtmlToHtml {
				Header = null, Footer = null, OutputHtmlFragment = true,
				HtmlTagCallback = (ctx, writer) => {
					tags.Add (ctx.TagName);
					ctx.WriteTag (writer, true);
				}
			};
			var result = converter.Convert (html);

			// The document structure tags are dropped without being passed to the HtmlTagCallback.
			Assert.That (result, Is.EqualTo (expected));
			Assert.That (tags, Has.None.AnyOf ("html", "head", "body", "title", "meta", "style"));
		}

		[TestCase ("<head><math></head><script><t>", "<math><script><t>")]
		[TestCase ("<head><title>T</title><div>D</div></head><body>B</body>", "<div>D</div>B")]
		[TestCase ("<head><title>T</title>junk<style>s</style></head>B", "junk<style>s</style>B")]
		[TestCase ("<head><title>T</title><math><mi>x</mi></head><script><t>", "<math><mi>x</mi><script><t>")]
		[TestCase ("<head> \r\n<title>T</title> </head>B", "B")]
		[TestCase ("<head><o:p>x</o:p></head>", "<o:p>x</o:p>")]
		[TestCase ("<head><body>B</body>", "B")]
		[TestCase ("<head><meta charset=utf-8></body>B", "B")]
		[TestCase ("<head/><title>T</title>B", "B")]
		[TestCase ("<head>A</head><head>B</head>", "AB")]
		[TestCase ("<head><head><title>T</title></head>B</head>", "B")]
		[TestCase ("<p>A</p><head><style>s</style></head>", "<p>A</p><style>s</style>")]
		[TestCase ("A<head><title>T</title></head>", "A<title>T</title>")]
		[TestCase ("<title>T</title><head><title>U</title></head>B", "<title>T</title>B")]
		[TestCase ("<head><template><div>D</div></head></template>X</head>B", "XB")]
		[TestCase ("<head><template><math></template></head>B", "B")]
		[TestCase ("<head><noscript><b>x</b></noscript></head>B", "<b>x</b>B")]
		public void TestOutputHtmlFragmentImplicitlyClosesHead (string html, string expected)
		{
			var converter = new HtmlToHtml {
				Header = null, Footer = null, OutputHtmlFragment = true,
				HtmlTagCallback = (ctx, writer) => ctx.WriteTag (writer, true)
			};
			var result = converter.Convert (html);

			// Browsers implicitly close the <head> element at the first start tag or non-whitespace text that does not
			// belong in the <head>, so only the content that precedes it gets removed.
			Assert.That (result, Is.EqualTo (expected));

			// Converting the output again must not change it.
			Assert.That (converter.Convert (result), Is.EqualTo (expected));
		}

		[Test]
		public void TestOutputHtmlFragmentFalse ()
		{
			const string html = "<!DOCTYPE html><html><head><title>t</title></head><body>x</body></html>";
			var converter = new HtmlToHtml { Header = null, Footer = null };

			Assert.That (converter.OutputHtmlFragment, Is.False);
			Assert.That (converter.Convert (html), Is.EqualTo (html));
		}

		[TestCase ("<div><span><b><i>x<img src=x onerror=alert(1)>&amp;</i></b>",  "<div><span><b><i>x&lt;img src=x onerror=alert(1)&gt;&amp;amp;&lt;/i&gt;&lt;/b&gt;")]
		[TestCase ("<div><span><svg><style><img src=x onerror=alert(1)></style>", "<div><span><svg><style>&lt;img src=x onerror=alert(1)&gt;&lt;/style&gt;")]
		[TestCase ("<div><div><div><div><span><b>x</b><img src=x>", "<div><div><div><div><span><b>x</b><img src=\"x\"/>")]
		public void TestMaxElementDepthExceeded (string html, string expected)
		{
			// Once the depth limit is exceeded, the remainder of the input must be written as encoded text so that
			// no tags can be hidden from the HtmlTagCallback.
			var converter = new HtmlToHtml { Header = null, Footer = null, MaxElementDepth = 3 };
			var result = converter.Convert (html);

			Assert.That (result, Is.EqualTo (expected));
		}

		[Test]
		public void TestMaxElementDepthNestedTables ()
		{
			var builder = new StringBuilder ();

			for (int i = 0; i < 100000; i++)
				builder.Append ("<table><tr><td>");
			builder.Append ("<img src=x onerror=alert(1)>");

			var converter = new HtmlToHtml { Header = null, Footer = null };
			var result = converter.Convert (builder.ToString ());

			Assert.That (result, Does.EndWith ("&lt;img src=x onerror=alert(1)&gt;"));
			Assert.That (result, Does.Not.Contain ("<img"));
		}

		void SupressInnerContentCallback (HtmlTagContext ctx, HtmlWriter htmlWriter)
		{
			ctx.InvokeCallbackForEndTag = true;

			//discard html content from unnecessary tags
			if (ctx.TagId == HtmlTagId.Head || ctx.TagId == HtmlTagId.Script || ctx.TagId == HtmlTagId.Style) {
				ctx.SuppressInnerContent = true;
			} else {
				if (ctx.TagId == HtmlTagId.Image && !ctx.IsEndTag) {
					foreach (var attribute in ctx.Attributes) {
						if (attribute.Id == HtmlAttributeId.Src)
							htmlWriter.WriteText (attribute.Value + " ");
					}
				} else if (ctx.TagId == HtmlTagId.A) {
					foreach (var attribute in ctx.Attributes) {
						if (attribute.Id == HtmlAttributeId.Href)
							htmlWriter.WriteText (" [ " + attribute.Value + " ] ");
					}
				} else {
					//add new line for p, div or br tags
					if (ctx.TagId == HtmlTagId.P || ctx.TagId == HtmlTagId.Div || ctx.TagId == HtmlTagId.Br) {
						htmlWriter.WriteText (Environment.NewLine);
					} else {
						foreach (var attribute in ctx.Attributes) {
							if (attribute.Id == HtmlAttributeId.Src)
								htmlWriter.WriteText (attribute.Value);
						}
					}
				}
			}
		}

		[Test]
		public void TestSupressInnerContent ()
		{
			const string input = "<html xmlns:v=\"urn:schemas-microsoft-com:vml\" xmlns:o=\"urn:schemas-microsoft-com:office:office\" xmlns:w=\"urn:schemas-microsoft-com:office:word\" xmlns:m=\"http://schemas.microsoft.com/office/2004/12/omml\"xmlns=\"http://www.w3.org/TR/REC-html40\"><head><meta http-equiv=Content-Type content=\"text/html; charset=iso-8859-2\"><meta name=Generator content=\"Microsoft Word 15 (filtered medium)\"><!--[if !mso]><style>v\\:* {behavior:url(#default#VML);}\r\no\\:* {behavior:url(#default#VML);}\r\nw\\:* {behavior:url(#default#VML);}\r\n.shape{behavior:url(#default#VML);}\r\n</style><![endif]--><style><!--\r\n/* Font Definitions */\r\n@font-face\r\n\t{font-family:\"Cambria Math\";\r\n\tpanose-1:2 4 5 3 5 4 6 3 2 4;}\r\n@font-face\r\n\t{font-family:Calibri;\r\n\tpanose-1:2 15 5 2 2 2 4 3 2 4;}\r\n@font-face\r\n\t{font-family:\"Segoe UI\";\r\n\tpanose-1:2 11 5 2 4 2 4 2 2 3;}\r\n@font-face\r\n\t{font-family:Verdana;\r\n\tpanose-1:2 11 6 4 3 5 4 4 2 4;}\r\n/* Style Definitions */\r\np.MsoNormal, li.MsoNormal, div.MsoNormal\r\n\t{margin:0cm;\r\n\tmargin-bottom:.0001pt;\r\n\tfont-size:11.0pt;\r\n\tfont-family:\"Calibri\",sans-serif;\r\n\tmso-fareast-language:EN-US;}\r\nh3\r\n\t{mso-style-priority:9;\r\n\tmso-style-link:\"Heading 3 Char\";\r\n\tmso-margin-top-alt:auto;\r\n\tmargin-right:0cm;\r\n\tmso-margin-bottom-alt:auto;\r\n\tmargin-left:0cm;\r\n\tfont-size:13.5pt;\r\n\tfont-family:\"Times New Roman\",serif;}\r\na:link, span.MsoHyperlink\r\n\t{mso-style-priority:99;\r\n\tcolor:#0563C1;\r\n\ttext-decoration:underline;}\r\na:visited,span.MsoHyperlinkFollowed\r\n\t{mso-style-priority:99;\r\n\tcolor:#954F72;\r\n\ttext-decoration:underline;}\r\nspan.Heading3Char\r\n\t{mso-style-name:\"Heading 3 Char\";\r\n\tmso-style-priority:9;\r\n\tmso-style-link:\"Heading 3\";\r\n\tfont-family:\"Times New Roman\",serif;\r\n\tmso-fareast-language:FR;\r\n\tfont-weight:bold;}\r\nspan.EmailStyle18\r\n\t{mso-style-type:personal;\r\n\tfont-family:\"Calibri\",sans-serif;\r\n\tcolor:windowtext;}\r\nspan.EmailStyle19\r\n\t{mso-style-type:personal-reply;\r\n\tfont-family:\"Calibri\",sans-serif;\r\n\tcolor:#1F497D;}\r\n.MsoChpDefault\r\n\t{mso-style-type:export-only;\r\n\tfont-size:10.0pt;}\r\n@page WordSection1\r\n\t{size:612.0pt 792.0pt;\r\n\tmargin:70.85pt 70.85pt 70.85pt 70.85pt;}\r\ndiv.WordSection1\r\n\t{page:WordSection1;}\r\n--></style><!--[if gte mso 9]><xml>\r\n<o:shapedefaults v:ext=\"edit\" spidmax=\"1026\" />\r\n</xml><![endif]--><!--[if gte mso 9]><xml>\r\n<o:shapelayout v:ext=\"edit\">\r\n<o:idmap v:ext=\"edit\" data=\"1\" />\r\n</o:shapelayout></xml><![endif]--></head><body lang=FR link=\"#0563C1\" vlink=\"#954F72\">Here is the body content which seems fine so far</body></html>";
			const string expected = "Here is the body content which seems fine so far";
			var converter = new HtmlToHtml { HtmlTagCallback = SupressInnerContentCallback };

			var result = converter.Convert (input);

			Assert.That (result, Is.EqualTo (expected));
		}

		static void RemoveImagesCallback (HtmlTagContext ctx, HtmlWriter htmlWriter)
		{
			if (ctx.TagId == HtmlTagId.Image) {
				ctx.DeleteTag = true;
				ctx.DeleteEndTag = true;
			} else {
				ctx.WriteTag (htmlWriter, true);
			}
		}

		static void RemoveImagesAndNoScriptTagsCallback (HtmlTagContext ctx, HtmlWriter htmlWriter)
		{
			if (ctx.TagId == HtmlTagId.Image || ctx.TagId == HtmlTagId.NoScript) {
				ctx.DeleteTag = true;
				ctx.DeleteEndTag = true;
			} else {
				ctx.WriteTag (htmlWriter, true);
			}
		}

		[Test]
		public void TestNoScriptUnwrap ()
		{
			const string input = "<p>text</p><noscript><img src=\"http://example.com/tracker.png\"><p>fallback</p></noscript>";
			const string expected = "<p>text</p><p>fallback</p>";
			var converter = new HtmlToHtml { HtmlTagCallback = RemoveImagesCallback };

			// Note: the content of the <noscript> element is passed to the callback and the <noscript> tags are removed
			var result = converter.Convert (input);

			Assert.That (result, Is.EqualTo (expected));
		}

		[Test]
		public void TestNoScriptUnwrapNoCallback ()
		{
			const string input = "<head><noscript><link rel=\"stylesheet\" href=\"x.css\"></noscript></head><body><noscript/>a<NOSCRIPT>b</NoScript>c</body>";
			const string expected = "<head><link rel=\"stylesheet\" href=\"x.css\"/></head><body>abc</body>";
			var converter = new HtmlToHtml ();

			var result = converter.Convert (input);

			Assert.That (result, Is.EqualTo (expected));
		}

		static void RecordTagsCallback (HtmlTagContext ctx, HtmlWriter htmlWriter, List<string> tags)
		{
			tags.Add (ctx.IsEndTag ? "/" + ctx.TagName : ctx.TagName);
			ctx.WriteTag (htmlWriter, true);
		}

		[Test]
		public void TestNoScriptUnwrapCallbackNeverSeesNoScriptTags ()
		{
			const string input = "<div><noscript><b>x</b></noscript></div>";
			var tags = new List<string> ();
			var converter = new HtmlToHtml { HtmlTagCallback = (ctx, writer) => {
				ctx.InvokeCallbackForEndTag = true;
				RecordTagsCallback (ctx, writer, tags);
			} };

			var result = converter.Convert (input);

			Assert.That (result, Is.EqualTo ("<div><b>x</b></div>"));
			Assert.That (tags, Is.EqualTo (new[] { "div", "b", "/b", "/div" }));
		}

		[TestCase ("<noscript><style></noscript><img src=x onerror=alert(1)></style></noscript>", "<style></noscript><img src=x onerror=alert(1)></style>")]
		[TestCase ("<noscript><!--</noscript><img src=x onerror=alert(1)>--></noscript>", "<!--</noscript><img src=x onerror=alert(1)>-->")]
		[TestCase ("<noscript><p title=\"</noscript><img src=x onerror=alert(1)>\"></p></noscript>", "<p title=\"&lt;/noscript&gt;&lt;img src=x onerror=alert(1)&gt;\"></p>")]
		public void TestNoScriptUnwrapXss (string input, string expected)
		{
			var converter = new HtmlToHtml { HtmlTagCallback = RemoveImagesCallback };

			// Note: without the <noscript> tags, the output is interpreted the same regardless of whether
			// scripting is enabled in the renderer, so the embedded "</noscript>" is harmless.
			var result = converter.Convert (input);

			Assert.That (result, Is.EqualTo (expected));
		}

		[TestCase ("<span><noscript><svg></span>x", "<span><svg>x")]
		[TestCase ("<span><noscript><svg></span>x</noscript></span>y", "<span><svg>x</svg></span>y")]
		[TestCase ("<span><noscript><math><mi></span>x", "<span><math><mi>x")]
		public void TestNoScriptUnwrapIgnoredEndTag (string input, string expected)
		{
			var converter = new HtmlToHtml ();

			// Note: The </span> end tag is ignored because the <noscript> element is in the "special" category. If it was
			// written to the output (without the <noscript> tags), it would no longer be ignored and would implicitly
			// close the SVG or MathML elements when the output is parsed again.
			var result = converter.Convert (input);

			Assert.That (result, Is.EqualTo (expected));
			Assert.That (converter.Convert (result), Is.EqualTo (result), "converted again");
		}

		[TestCase ("</a><p>")]
		[TestCase ("</a></a><p>")]
		public void TestNoScriptUnwrapMovedAnchor (string tail)
		{
			const string prefix = "<a><div><div><div><ul><ul><noscript><ul><div><p>";
			const string expected = "<a><div><div><div><ul><ul><ul><div><p></a></a><p>";
			var converter = new HtmlToHtml ();

			// The first </a> moves the anchor across eight emitted blocks; the next </a> or <p> closes it.
			var result = converter.Convert (prefix + tail);

			Assert.That (result, Is.EqualTo (expected));
			Assert.That (converter.Convert (result), Is.EqualTo (result), "converted again");
		}

		[TestCase ("svg")]
		[TestCase ("math")]
		public void TestNoScriptUnwrapIgnoredFormattingMoves (string foreign)
		{
			var blocks = string.Concat (Enumerable.Repeat ("<div>", 7));
			var input = $"<a>{blocks}<noscript><{foreign}></a><div></a>{blocks}<p></a><p>";
			var expected = $"<a>{blocks}<{foreign}></{foreign}><div></a>{blocks}<p></a></a><p>";
			var converter = new HtmlToHtml ();

			var result = converter.Convert (input);
			Assert.That (result, Is.EqualTo (expected));
			Assert.That (converter.Convert (result), Is.EqualTo (result), "converted again");
		}

		[TestCase ("dt", "dd")]
		[TestCase ("dd", "dt")]
		[TestCase ("li", "li")]
		public void TestNoScriptUnwrapBetweenListItems (string first, string next)
		{
			const string blocks = "<div><div><div><div><div><div><p>";
			var input = $"<a><{first}><noscript><{next}>{blocks}</a><p>";
			var expected = $"<a><{first}><{next}>{blocks}</a></a><p>";
			var converter = new HtmlToHtml ();

			var result = converter.Convert (input);
			Assert.That (result, Is.EqualTo (expected));
			Assert.That (converter.Convert (result), Is.EqualTo (result), "converted again");

			converter.NoScriptHandling = HtmlNoScriptHandling.ScriptingDisabled;
			Assert.That (converter.Convert (input), Is.EqualTo (input), "wrapper retained");
		}

		[TestCase ("<noscript>", "", "</a>")]
		[TestCase ("<noscript><noscript>", "", "</a>")]
		[TestCase ("<span><noscript>", "<span>", "")]
		public void TestNoScriptUnwrapBetweenHeadings (string wrappers, string retained, string anchorEnd)
		{
			var input = $"<h1>{wrappers}<h2></h2><p><a></h1><p>";
			var expected = $"<h1>{retained}<h2></h2><p><a></h1>{anchorEnd}<p>";
			var converter = new HtmlToHtml ();

			var result = converter.Convert (input);
			Assert.That (result, Is.EqualTo (expected));
			Assert.That (converter.Convert (result), Is.EqualTo (result), "converted again");

			converter.NoScriptHandling = HtmlNoScriptHandling.ScriptingDisabled;
			Assert.That (converter.Convert (input), Is.EqualTo (input), "wrapper retained");
		}

		[TestCase ("<noscript>", "")]
		[TestCase ("<noscript><noscript>", "")]
		[TestCase ("<noscript><span><noscript>", "<span>")]
		public void TestUnwrapNoScriptBetweenNestedAnchors (string wrappers, string retained)
		{
			// A second synthetic </a> would move the outer anchor across seven divs and the paragraph.
			var prefix = "<a>" + Repeat ("<div>", 7) + "<p><a>";
			var input = prefix + wrappers + "<a>link<p><svg></a>";
			var expected = prefix + retained + "<a>link</a><p><svg></a>";
			var converter = new HtmlToHtml ();

			var output = converter.Convert (input);
			Assert.That (output, Is.EqualTo (expected));
			Assert.That (converter.Convert (output), Is.EqualTo (output), "Convert again");
		}

		[TestCase ("<a><noscript><a>one</noscript>two<svg></a>", "<a><a>one</a>two<svg>")]
		[TestCase ("<a><div><noscript><a>one</noscript>two<svg></a>", "<a><div><a>one</a>two<svg></svg></a>")]
		public void TestUnwrapNoScriptClosesNestedAnchor (string input, string expected)
		{
			var converter = new HtmlToHtml ();

			Assert.That (converter.Convert (input), Is.EqualTo (expected));
			Assert.That (converter.Convert (expected), Is.EqualTo (expected), "Convert again");
		}

		[Test]
		public void TestNoScriptUnwrapClosesAnchorAfterSevenBlocks ()
		{
			const string prefix = "<a><div><div><div><div><div><div><div>";
			var converter = new HtmlToHtml ();

			var result = converter.Convert (prefix + "<noscript><noscript><i><noscript></a>note");

			Assert.That (result, Is.EqualTo (prefix + "<i></a>note"));
			Assert.That (converter.Convert (result), Is.EqualTo (result), "converted again");
		}

		[TestCase (2, "</svg></a>")]
		[TestCase (7, "</svg></a>")]
		[TestCase (8, "</a>")]
		public void TestAnchorMovesAcrossFoldedBlocksAtDepthLimit (int blocks, string endTags)
		{
			var prefix = "<li><a>" + string.Concat (Enumerable.Repeat ("<div>", blocks)) + "<svg>sample";
			var converter = new HtmlToHtml { MaxElementDepth = 4, LimitExceededBehavior = HtmlLimitExceededBehavior.Throw };

			var result = converter.Convert (prefix + "</a>");
			Assert.That (result, Is.EqualTo (prefix + endTags));

			converter.MaxElementDepth = 4096;
			Assert.That (converter.Convert (result), Is.EqualTo (result), "converted again");
		}

		[Test]
		public void TestOutputHtmlFragmentKeepsMovedFormattingElementOpen ()
		{
			const string input = "<a><div><div><div><div><div><div><div><noscript><svg></a><p>";
			const string expected = "<a><div><div><div><div><div><div><div><svg></svg><p>";
			var converter = new HtmlToHtml { OutputHtmlFragment = true };
			var result = converter.Convert (input);

			Assert.That (result, Is.EqualTo (expected));
			Assert.That (converter.Convert (result), Is.EqualTo (result), "converted again");
		}

		static void RemoveFramesetTagsCallback (HtmlTagContext ctx, HtmlWriter htmlWriter)
		{
			if (ctx.TagId == HtmlTagId.FrameSet) {
				ctx.DeleteTag = true;
				ctx.DeleteEndTag = true;
			} else {
				ctx.WriteTag (htmlWriter, true);
			}
		}

		[TestCase ("<frameset><textarea><!--</textarea><img src=x onerror=alert(1)>--></frameset>", false, "<frameset><!--</textarea><img src=x onerror=alert(1)>--></frameset>")]
		[TestCase ("<frameset><textarea><!--</textarea><img src=x onerror=alert(1)>--></frameset>", true, "<!--</textarea><img src=x onerror=alert(1)>-->")]
		[TestCase ("<frameset><frame src=\"a\"><noframes><b>x</b></noframes><style><frame src=\"b\"></frameset><svg><title>", false, "<frameset><frame src=\"a\"><noframes><b>x</b></noframes><frame src=\"b\"></frameset>")]
		[TestCase ("<frameset><frame src=\"a\"><noframes><b>x</b></noframes><style><frame src=\"b\"></frameset><svg><title>", true, "<frame src=\"a\"><noframes><b>x</b></noframes><frame src=\"b\">")]
		[TestCase ("x<frameset><textarea><!--</textarea><img src=x>-->", true, "x<textarea><!--</textarea>-->")]
		public void TestFramesetIgnoredTags (string input, bool removeFrameset, string expected)
		{
			var converter = new HtmlToHtml {
				HtmlTagCallback = (ctx, writer) => {
					if (ctx.TagId == HtmlTagId.Image) {
						ctx.DeleteTag = true;
						ctx.DeleteEndTag = true;
					} else if (removeFrameset) {
						RemoveFramesetTagsCallback (ctx, writer);
					} else {
						ctx.WriteTag (writer, true);
					}
				}
			};

			// Note: Once a <frameset> has replaced the <body>, browsers ignore tags such as <textarea>, <style> or <svg>, so they
			// did not switch the tokenizer state. If they were written to the output, they would no longer be ignored when the
			// <frameset> tag is removed by the callback (allowing the <img> tag hidden in the comment to escape it), so they get
			// dropped. The last input has non-whitespace text before the <frameset>, so browsers ignore the <frameset> instead.
			var result = converter.Convert (input);

			Assert.That (result, Is.EqualTo (expected));
			Assert.That (converter.Convert (result), Is.EqualTo (result), "converted again");
		}

		[TestCase ("<body><frameset><d>x</d>", false, "<body><d>x</d>")]
		[TestCase ("<body><frameset><d>x</d>", true, "<d>x</d>")]
		[TestCase ("<div><template></template></div><frameset><d>x</d>", false, "<div><template></template></div><d>x</d>")]
		[TestCase ("<div><template></template></div><frameset><d>x</d>", true, "<div><template></template></div><d>x</d>")]
		[TestCase ("x<frameset><d>y</d></frameset>", false, "x<d>y</d></frameset>")]
		[TestCase ("<frameset></frameset><<frameset>>", false, "<frameset></frameset>&lt;>")]
		[TestCase ("<frameset></frameset><<frameset>>", true, "<frameset></frameset>&lt;>")]
		[TestCase ("<frameset></frameset></html><frameset>", false, "<frameset></frameset>")]
		[TestCase ("<frameset><frame><frameset><frame></frameset></frameset>", true, "<frameset><frame><frameset><frame></frameset></frameset>")]
		public void TestIgnoredFramesetStartTag (string input, bool fragment, string expected)
		{
			var converter = new HtmlToHtml { OutputHtmlFragment = fragment };

			// Note: Browsers ignore a <frameset> start tag once the <body> has been inserted and the frameset-ok flag is "not ok"
			// (e.g. after a <body> start tag, a <template> in the body or non-whitespace text), so it gets dropped. Otherwise, it
			// would replace the <body> when the output is interpreted without the tokens that cleared the flag (e.g. a fragment
			// omits the <body> tag and the <head>).
			var result = converter.Convert (input);

			Assert.That (result, Is.EqualTo (expected));
			Assert.That (converter.Convert (result), Is.EqualTo (result), "converted again");
		}

		[Test]
		public void TestNoScriptScriptingEnabled ()
		{
			const string input = "<p>text</p><noscript><img src=\"http://example.com/tracker.png\"></noscript>";
			var converter = new HtmlToHtml { HtmlTagCallback = RemoveImagesCallback, NoScriptHandling = HtmlNoScriptHandling.ScriptingEnabled };

			// Note: the content of the <noscript> element is raw text and is not passed to the callback
			var result = converter.Convert (input);

			Assert.That (result, Is.EqualTo (input));
		}

		[Test]
		public void TestNoScriptScriptingDisabled ()
		{
			const string input = "<p>text</p><noscript><img src=\"http://example.com/tracker.png\"></noscript>";
			const string expected = "<p>text</p><noscript></noscript>";
			var converter = new HtmlToHtml { HtmlTagCallback = RemoveImagesCallback, NoScriptHandling = HtmlNoScriptHandling.ScriptingDisabled };

			var result = converter.Convert (input);

			Assert.That (result, Is.EqualTo (expected));
		}

		[TestCase ("<noscript><style></noscript><img src=x onerror=alert(1)></style></noscript>", "<style></noscript><img src=x onerror=alert(1)></style>")]
		[TestCase ("<noscript><!--</noscript><img src=x onerror=alert(1)>--></noscript>", "<!--</noscript><img src=x onerror=alert(1)>-->")]
		[TestCase ("<noscript><p title=\"</noscript><img src=x onerror=alert(1)>\"></p></noscript>", "<p title=\"&lt;/noscript&gt;&lt;img src=x onerror=alert(1)&gt;\"></p>")]
		public void TestNoScriptScriptingDisabledRemoveNoScriptTags (string input, string expected)
		{
			var converter = new HtmlToHtml { HtmlTagCallback = RemoveImagesAndNoScriptTagsCallback, NoScriptHandling = HtmlNoScriptHandling.ScriptingDisabled };

			// Note: without the <noscript> tags, the output is interpreted the same regardless of whether
			// scripting is enabled in the renderer, so the embedded "</noscript>" is harmless.
			var result = converter.Convert (input);

			Assert.That (result, Is.EqualTo (expected));
		}

		[Test]
		public void TestFilterComments ()
		{
			const string input = "<html><head><!-- this is a comment --></head><body>Here is the body content <!-- this is another comment -->which seems fine so far</body></html>";
			const string expected = "<html><head></head><body>Here is the body content which seems fine so far</body></html>";
			var converter = new HtmlToHtml { FilterComments = true };

			var result = converter.Convert (input);

			Assert.That (result, Is.EqualTo (expected));
		}

		[Test]
		public void TestHeaderFooter ()
		{
			const string input = "<body>Here is the body content which seems fine so far</body>";
			const string expected = "<html><head></head><body>Here is the body content which seems fine so far</body></html>";
			var converter = new HtmlToHtml {
				HeaderFormat = HeaderFooterFormat.Html,
				Header = "<html><head></head>",
				FooterFormat = HeaderFooterFormat.Html,
				Footer = "</html>"
			};

			var result = converter.Convert (input);

			Assert.That (result, Is.EqualTo (expected));
		}

		[Test]
		public void TestTextHeaderFooter ()
		{
			const string input = "<body>Here is the body content which seems fine so far</body>";
			const string expected = "<div dir=\"auto\">&lt;html&gt;&lt;head&gt;&lt;/head&gt;</div><body>Here is the body content which seems fine so far</body><div dir=\"auto\">&lt;/html&gt;</div>";
			var converter = new HtmlToHtml {
				HeaderFormat = HeaderFooterFormat.Text,
				Header = "<html><head></head>",
				FooterFormat = HeaderFooterFormat.Text,
				Footer = "</html>"
			};

			var result = converter.Convert (input);

			Assert.That (result, Is.EqualTo (expected));
		}

		[Test]
		public void TestIssue808 ()
		{
			const string input = "<html><body>I'm on holiday until&nbsp; June 17, 2022.&#13;</body></html>";
			const string expected = "<html><body>I'm on holiday until&nbsp; June 17, 2022.&#13;</body></html>";
			var converter = new HtmlToHtml ();

			var result = converter.Convert (input);

			Assert.That (result, Is.EqualTo (expected));
		}

		static void SuppressXCallback (HtmlTagContext ctx, HtmlWriter htmlWriter)
		{
			if (ctx.TagName.Equals ("x", StringComparison.OrdinalIgnoreCase))
				ctx.SuppressInnerContent = true;

			ctx.WriteTag (htmlWriter, true);
		}

		[TestCase ("<a><b>1</a>2</b>3", "<a><b>1</a>2</b>3")]
		[TestCase ("<x>1<y>2</x>3</y>4", "<x></x>3</y>4")]
		[TestCase ("<x>1<X>2</x>3</X>4", "<x></X>4")]
		[TestCase ("<y><x>1</y>2</x>3<x>4</X>5", "<y><x></x>3<x></X>5")]
		[TestCase ("<x>1<x>2<x>3</x>4</x>5</x>6", "<x></x>6")]
		[TestCase ("</x>1<x>2</y>3</x>4</x>5", "</x>1<x></x>4</x>5")]
		public void TestOutOfOrderEndTags (string input, string expected)
		{
			var converter = new HtmlToHtml { HtmlTagCallback = SuppressXCallback };

			var result = converter.Convert (input);

			Assert.That (result, Is.EqualTo (expected));
		}

		// The tokenizer used to leak the first few characters following a short bogus DOCTYPE keyword into the
		// name of the next tag, which then caused HtmlWriter to throw an ArgumentException for the invalid tag name.
		[TestCase ("<!DOCTYPE html </DIV><DIV class=x>y</DIV>", "<!DOCTYPE html><DIV class=\"x\">y</DIV>")]
		[TestCase ("<!DOCTYPE html bog><p>y</p>", "<!DOCTYPE html><p>y</p>")]
		public void TestShortBogusDocTypeKeyword (string input, string expected)
		{
			var converter = new HtmlToHtml ();

			var result = converter.Convert (input);

			Assert.That (result, Is.EqualTo (expected));
		}

		// HtmlDocTypeToken.WriteTo used to always quote identifiers with double quotes, so a single-quoted identifier
		// that contained a double quote did not survive a round-trip.
		[TestCase ("<!DOCTYPE x SYSTEM 'a\"b'><p>y</p>", null, "a\"b")]
		[TestCase ("<!DOCTYPE x PUBLIC 'a\"b' 'c\"d'><p>y</p>", "a\"b", "c\"d")]
		[TestCase ("<!DOCTYPE x PUBLIC \"a'b\" 'c'><p>y</p>", "a'b", "c")]
		[TestCase ("<!DOCTYPE x SYSTEM 'a'><p>y</p>", null, "a")]
		public void TestDocTypeIdentifierQuotes (string input, string publicIdentifier, string systemIdentifier)
		{
			var converter = new HtmlToHtml ();

			var result = converter.Convert (input);

			Assert.That (result, Is.EqualTo (input));

			var tokenizer = new HtmlTokenizer (new StringReader (result));

			Assert.That (tokenizer.ReadNextToken (out var token), Is.True);

			var doctype = (HtmlDocTypeToken) token;

			Assert.That (doctype.PublicIdentifier, Is.EqualTo (publicIdentifier));
			Assert.That (doctype.SystemIdentifier, Is.EqualTo (systemIdentifier));
			Assert.That (tokenizer.ReadNextToken (out token), Is.True);
			Assert.That (token.Kind, Is.EqualTo (HtmlTokenKind.Tag));
		}

		[Test]
		public void TestDocTypeIdentifierQuoteAfterSettingIdentifier ()
		{
			var tokenizer = new HtmlTokenizer (new StringReader ("<!DOCTYPE x SYSTEM 'a'>"));

			Assert.That (tokenizer.ReadNextToken (out var token), Is.True);

			var doctype = (HtmlDocTypeToken) token;

			doctype.SystemIdentifier = "it's";

			Assert.That (doctype.ToString (), Is.EqualTo ("<!DOCTYPE x SYSTEM \"it's\">"));
		}

		// Tags such as <body>, <img> and </div> implicitly close the open SVG and MathML elements. If such a tag was removed
		// (by OutputHtmlFragment or by the callback), the output used to remain in foreign content, where browsers parse the
		// content of <style> as markup, which allowed markup that the callback never saw to become live.
		[TestCase ("<svg><body><style><img src=x onerror=alert(1)></style>", true, "<svg></svg><style><img src=x onerror=alert(1)></style>")]
		[TestCase ("<svg><body><style><img src=x onerror=alert(1)></style>", false, "<svg></svg><body><style><img src=x onerror=alert(1)></style>")]
		[TestCase ("<svg><img src=y><style><img src=x onerror=alert(1)></style>", false, "<svg></svg><style><img src=x onerror=alert(1)></style>")]
		[TestCase ("<div><svg><g></div><style><img src=x onerror=alert(1)></style>", false, "<svg><g></g></svg><style><img src=x onerror=alert(1)></style>")]
		[TestCase ("<math><mtext><svg><p></math><b>x</b>", false, "<math><mtext><svg></svg><p></math><b>x</b>")]
		[TestCase ("<svg><g><g><g></p>x", false, "<svg><g><g><g></g></g></g></svg></p>x")]
		[TestCase ("<svg><g></svg>x", false, "<svg><g></g></svg>x")]
		[TestCase ("<mi/r><table><math><mi><e><tr>", false, "<mi r><table><math><mi><e></e></mi></math><tr>")]
		[TestCase ("<mi><table><math><mi><ne></mi></math><tr><b>x</b>", false, "<mi><table><math><mi><ne></mi></math></ne></mi></math><tr><b>x</b>")]
		[TestCase ("<table><math><mi><e/>x<table>", false, "<table><math><mi><e/>x</e></mi></math><table>")]
		[TestCase ("<table><math><mi><e/>x</mi></math><table>", false, "<table><math><mi><e/>x</mi></math></e></mi></math><table>")]
		[TestCase ("<svg><noscript><g><p>x", false, "<svg><g></g></svg><p>x")]
		[TestCase ("<table><math><mi><noscript><span><span></noscript><table>", false, "<table><math><mi><span><span></span></span></mi></math><table>")]
		public void TestImplicitlyClosedForeignElements (string input, bool fragment, string expected)
		{
			var converter = new HtmlToHtml {
				OutputHtmlFragment = fragment,
				HtmlTagCallback = (ctx, htmlWriter) => {
					if (ctx.TagId == HtmlTagId.Image || ctx.TagId == HtmlTagId.Div) {
						ctx.DeleteTag = true;
						ctx.DeleteEndTag = true;
						return;
					}

					ctx.WriteTag (htmlWriter, true);
				}
			};

			var result = converter.Convert (input);

			Assert.That (result, Is.EqualTo (expected));
			Assert.That (converter.Convert (result), Is.EqualTo (expected), "Convert again");
		}

		[Test]
		public void TestUnwrapNoScriptClosesAnchor (
			[Values (HtmlNoScriptHandling.Unwrap, HtmlNoScriptHandling.ScriptingDisabled)] HtmlNoScriptHandling mode,
			[Values (false, true)] bool invokeCallback)
		{
			const string input = "<p><noscript><a>one</noscript>two<p>three";
			var expected = mode == HtmlNoScriptHandling.Unwrap ? "<p><a>one</a>two<p>three" : input;
			int anchorEndTags = 0;
			var converter = new HtmlToHtml {
				NoScriptHandling = mode,
				HtmlTagCallback = (ctx, writer) => {
					if (ctx.TagId == HtmlTagId.A) {
						if (ctx.IsEndTag)
							anchorEndTags++;
						else
							ctx.InvokeCallbackForEndTag = invokeCallback;
					}
					ctx.WriteTag (writer, true);
				}
			};

			Assert.That (converter.Convert (input), Is.EqualTo (expected));
			Assert.That (anchorEndTags, Is.EqualTo (invokeCallback && mode == HtmlNoScriptHandling.Unwrap ? 1 : 0));
			Assert.That (converter.Convert (expected), Is.EqualTo (expected), "Convert again");
		}

		[Test]
		public void TestUnwrapNoScriptClosesFormatting (
			[Values ("i", "b", "em", "font")] string name,
			[Values (false, true)] bool chunked, [Values (false, true)] bool invokeCallback)
		{
			var input = $"><noscript><{name}>one</noscript><svg></{name}>";
			var expected = $"><{name}>one</{name}><svg></{name}>";
			var endTags = new List<string> ();
			var converter = new HtmlToHtml {
				HtmlTagCallback = (ctx, writer) => {
					if (ctx.TagName == name) {
						if (ctx.IsEndTag)
							endTags.Add (ctx.TagName);
						else
							ctx.InvokeCallbackForEndTag = invokeCallback;
					}
					ctx.WriteTag (writer, true);
				}
			};
			using var stream = new IO.ChunkedReadStream (Encoding.UTF8.GetBytes (input), chunked ? 1 : 4096);
			using var writer = new StringWriter ();

			converter.Convert (stream, writer);

			Assert.That (writer.ToString (), Is.EqualTo (expected));
			Assert.That (endTags.Count, Is.EqualTo (invokeCallback ? 2 : 1));
			Assert.That (converter.Convert (expected), Is.EqualTo (expected), "Convert again");
		}

		[TestCase ("><noscript><i><b></noscript><svg></b></i>", "><i><b></b></i><svg></b></i>")]
		[TestCase ("><noscript><i><i></noscript><svg></i>", "><i><i></i></i><svg></i>")]
		public void TestUnwrapNoScriptClosesNestedFormatting (string input, string expected)
		{
			var converter = new HtmlToHtml ();

			Assert.That (converter.Convert (input), Is.EqualTo (expected));
			Assert.That (converter.Convert (expected), Is.EqualTo (expected), "Convert again");
		}

		[TestCase ("<div><i>text</div>", "</i>")]
		[TestCase ("<span><a>text</span>", "</a>")]
		public void TestReconstructedFormattingEndTagInSvg (string prefix, string endTag)
		{
			const string title = "<title>sample</title>";
			var input = prefix + "<svg>" + endTag + title;
			var converter = new HtmlToHtml ();
			var output = converter.Convert (input);

			Assert.That (output, Is.EqualTo (prefix + "<svg>" + title));
			Assert.That (converter.Convert (output), Is.EqualTo (output), "Convert again");

			// A parser that reconstructs formatting should leave the title inside the SVG in the output.
			converter.EnableFormattingRecovery = true;
			Assert.That (converter.Convert (output), Is.EqualTo (output), "Reparse with recovery");
			Assert.That (converter.Convert (input), Is.EqualTo (prefix + "<svg></svg>" + endTag + title));
		}

		[TestCase ("<span><a></span><math><mi><noscript><a>link</a>text</a>", "<span><a></span><math><mi><a>link</a>text")]
		[TestCase ("<div><i></div><svg><foreignObject><noscript><noscript></i>", "<div><i></div><svg><foreignObject>")]
		[TestCase ("<span><a></span><math><mi><span><noscript></a>", "<span><a></span><math><mi><span></a>")]
		public void TestUnwrapNoScriptAtForeignIntegrationPoint (string input, string expected)
		{
			var converter = new HtmlToHtml ();
			var output = converter.Convert (input);

			Assert.That (output, Is.EqualTo (expected));
			Assert.That (converter.Convert (output), Is.EqualTo (output), "Convert again");

			converter.NoScriptHandling = HtmlNoScriptHandling.ScriptingDisabled;
			Assert.That (converter.Convert (input), Is.EqualTo (input), "Wrapper retained");
		}

		[TestCase ("<svg><foreignObject>", "<noscript>")]
		[TestCase ("<math><mtext>", "<noscript><noscript>")]
		public void TestUnwrapNoScriptPreservesBogusCDataComment (string start, string wrappers)
		{
			var input = start + wrappers + "<![CDATA[x><b>text</b>";
			var converter = new HtmlToHtml ();
			var output = converter.Convert (input);

			Assert.That (output, Is.EqualTo (start + "</[CDATA[x><b>text</b>"));
			Assert.That (converter.Convert (output), Is.EqualTo (output), "Convert again");

			converter.NoScriptHandling = HtmlNoScriptHandling.ScriptingDisabled;
			Assert.That (converter.Convert (input), Is.EqualTo (input), "Wrapper retained");

			converter.NoScriptHandling = HtmlNoScriptHandling.Unwrap;
			converter.FilterComments = true;
			Assert.That (converter.Convert (output), Is.EqualTo (start + "<b>text</b>"), "Filter only the comment");
		}

		[TestCase ("<span><a>text</span><svg><a>link</a></a></svg>", "<span><a>text</span><svg><a>link</a></svg>")]
		[TestCase ("<div><em>text</div><math></em><mi>x</mi></math>", "<div><em>text</div><math><mi>x</mi></math>")]
		public void TestForeignEndTagAfterImplicitClosure (string input, string expected)
		{
			Assert.That (new HtmlToHtml ().Convert (input), Is.EqualTo (expected));
		}

		[Test]
		public void TestParagraphClosesAnchorBeforeSvg ([Values (false, true)] bool recover)
		{
			const string input = "<p><a><p><svg></a><title>sample</title>";
			var converter = new HtmlToHtml { EnableFormattingRecovery = recover };
			var output = converter.Convert (input);

			var expected = recover ? "<p><a><p><svg></svg></a><title>sample</title>" : "<p><a></a><p><svg></a><title>sample</title>";
			Assert.That (output, Is.EqualTo (expected));
			Assert.That (converter.Convert (output), Is.EqualTo (output), "Convert again");

			var tokenizer = new HtmlTokenizer (new StringReader (output)) { EnableFormattingRecovery = recover };
			while (tokenizer.ReadNextToken (out var token)) {
				if (token is HtmlTagToken tag && !tag.IsEndTag && tag.Id == HtmlTagId.Title) {
					// HTML title uses RCDATA; SVG title remains in the data state.
					Assert.That (tokenizer.TokenizerState, Is.EqualTo (recover ? HtmlTokenizerState.RcData : HtmlTokenizerState.Data));
					return;
				}
			}

			Assert.Fail ("Missing title start tag");
		}

		[TestCase (7, 1)]
		[TestCase (8, 2)]
		[TestCase (16, 3)]
		public void TestParagraphClosesAnchorAcrossBlocks (int blocks, int closures)
		{
			var prefix = "<p><a>" + string.Concat (Enumerable.Repeat ("<noscript>", blocks));
			var input = prefix + "<p>";
			var expected = prefix + string.Concat (Enumerable.Repeat ("</a>", closures)) + "<p>";
			var converter = new HtmlToHtml {
				NoScriptHandling = HtmlNoScriptHandling.ScriptingDisabled,
				HtmlTagCallback = (ctx, writer) => {
					if (ctx.TagId == HtmlTagId.A) {
						if (ctx.IsEndTag)
							Assert.That (ctx.InvokeCallbackForEndTag, Is.True, "Anchor context lost before the final end tag");
						else
							ctx.InvokeCallbackForEndTag = true;
					}

					ctx.WriteTag (writer, true);
				}
			};

			Assert.That (converter.Convert (input), Is.EqualTo (expected));
			Assert.That (converter.Convert (expected), Is.EqualTo (expected), "Convert again");

			converter.NoScriptHandling = HtmlNoScriptHandling.Unwrap;
			Assert.That (converter.Convert (input), Is.EqualTo ("<p><a></a><p>"));
		}

		[Test]
		public void TestParagraphClosesNestedAnchorsAcrossSharedBlocks ()
		{
			var blocks = string.Concat (Enumerable.Repeat ("<noscript>", 8));
			var prefix = "<p><a><noscript><a>" + blocks;
			var converter = new HtmlToHtml { NoScriptHandling = HtmlNoScriptHandling.ScriptingDisabled };
			var result = converter.Convert (prefix + "<p>");

			Assert.That (result, Is.EqualTo (prefix + string.Concat (Enumerable.Repeat ("</noscript>", 8)) + "</a></a><p>"));
			Assert.That (converter.Convert (result), Is.EqualTo (result), "Convert again");
		}

		[Test]
		public void TestParagraphPreservesDeletedAnchorEndTag ([Values (false, true)] bool suppress)
		{
			var converter = new HtmlToHtml {
				HtmlTagCallback = (ctx, writer) => {
					if (!ctx.IsEndTag && ctx.TagId == HtmlTagId.A) {
						ctx.DeleteTag = true;
						ctx.DeleteEndTag = true;
						ctx.SuppressInnerContent = suppress;
					} else {
						ctx.WriteTag (writer, true);
					}
				}
			};

			var output = converter.Convert ("<p><a>one<p>two</a>three");
			Assert.That (output, Is.EqualTo (suppress ? "<p>three" : "<p>one<p>twothree"));
		}

		[Test]
		public void TestAdoptionAgencyClosesForeignContent ([Values (false, true)] bool deleteFormatting)
		{
			const string input = "<a><p><svg></a><script><!--</script><script></script>";
			string expected = deleteFormatting ? "<p><svg></svg>" : "<a><p><svg></svg></a>";
			int scripts = 0;
			var converter = new HtmlToHtml {
				HtmlTagCallback = (ctx, writer) => {
					if (ctx.TagId == HtmlTagId.Script) {
						if (!ctx.IsEndTag)
							scripts++;
						ctx.DeleteTag = true;
						ctx.DeleteEndTag = true;
						ctx.SuppressInnerContent = true;
					} else if (deleteFormatting && ctx.TagId == HtmlTagId.A) {
						ctx.DeleteTag = true;
						ctx.DeleteEndTag = true;
					} else {
						ctx.WriteTag (writer, true);
					}
				}
			};

			Assert.That (converter.Convert (input), Is.EqualTo (expected));
			Assert.That (scripts, Is.EqualTo (2));
			Assert.That (converter.Convert (expected), Is.EqualTo (expected), "Convert again");
		}

		[Test]
		public void TestImplicitlyClosedForeignElementsWithDeletedEndTags ()
		{
			const string input = "<svg><g><a><body><style><img src=x onerror=alert(1)></style>";
			const string expected = "<svg><g><a></a></svg><style><img src=x onerror=alert(1)></style>";
			var converter = new HtmlToHtml {
				OutputHtmlFragment = true,
				HtmlTagCallback = (ctx, htmlWriter) => {
					if (ctx.TagName == "g") {
						ctx.DeleteEndTag = true;
						ctx.WriteTag (htmlWriter, false);
						return;
					}

					ctx.WriteTag (htmlWriter, true);
				}
			};

			var result = converter.Convert (input);

			Assert.That (result, Is.EqualTo (expected));
		}

		[Test]
		public void TestImplicitlyClosedForeignElementWithSuppressedContent ()
		{
			// The content that follows the tag that implicitly closed the suppressed <svg> element is no longer inside of it.
			const string input = "<svg><circle><body><b>x</b></svg>y";
			const string expected = "<b>x</b>y";
			var converter = new HtmlToHtml {
				OutputHtmlFragment = true,
				HtmlTagCallback = (ctx, htmlWriter) => {
					if (ctx.TagId == HtmlTagId.Unknown && ctx.TagName == "svg") {
						ctx.DeleteTag = true;
						ctx.DeleteEndTag = true;
						ctx.SuppressInnerContent = true;
						return;
					}

					ctx.WriteTag (htmlWriter, true);
				}
			};

			var result = converter.Convert (input);

			Assert.That (result, Is.EqualTo (expected));
		}

		[Test]
		public void TestIgnoredEndTagForForeignElement ()
		{
			// The </mi> and </math> end tags are ignored because the MathML <mi> element is special, so the <tr> closes <ne>, <mi> and
			// <math>, and the <script> is an HTML element. If the ignored end tags popped the wrong contexts, then the explicit end tags
			// written for the implicitly closed elements would leave <math> open, so the <script> would become a MathML element whose
			// content is a comment (which gets filtered out) when the output is converted again.
			const string input = "<mi><table><math><mi><ne></mi></math><tr><script><!--x--></script>";
			const string expected = "<mi><table><math><mi><ne></mi></math></ne></mi></math><tr><script><!--x--></script>";
			var converter = new HtmlToHtml { FilterComments = true };

			var result = converter.Convert (input);

			Assert.That (result, Is.EqualTo (expected));
			Assert.That (converter.Convert (result), Is.EqualTo (expected), "Convert again");
		}

		[Test]
		public void TestIgnoredEndTagForSuppressedElement ()
		{
			// The </div> end tag is ignored because the <td> is a scope boundary, so the content that follows it is still inside the <div>.
			const string input = "<div><table><tr><td>x</div>y</td></tr></table></div>z";
			const string expected = "z";
			var converter = new HtmlToHtml {
				OutputHtmlFragment = true,
				HtmlTagCallback = (ctx, htmlWriter) => {
					if (ctx.TagId == HtmlTagId.Div) {
						ctx.DeleteTag = true;
						ctx.DeleteEndTag = true;
						ctx.SuppressInnerContent = true;
						return;
					}

					ctx.WriteTag (htmlWriter, true);
				}
			};

			var result = converter.Convert (input);

			Assert.That (result, Is.EqualTo (expected));
		}

		static string Repeat (string value, int count)
		{
			var builder = new StringBuilder (value.Length * count);

			for (int i = 0; i < count; i++)
				builder.Append (value);

			return builder.ToString ();
		}

		// Prior to using HtmlTagContextStack, each of these took time quadratic in the number of unclosed tags
		// (100,000 unmatched end tags took over 2 minutes).
		[Test]
		public void TestManyUnclosedTagsFollowedByUnmatchedEndTags ()
		{
			const int count = 100000;
			var input = Repeat ("<b>", count) + "x" + Repeat ("</i>", count);
			var converter = new HtmlToHtml ();

			var result = converter.Convert (input);

			Assert.That (result, Is.EqualTo (input));
		}

		[Test]
		public void TestManyUnclosedTagsFollowedByReopenedOuterElement ()
		{
			const int count = 100000;
			var input = "<a>" + Repeat ("<b>", count) + Repeat ("</a><a>", count);
			var converter = new HtmlToHtml ();

			var result = converter.Convert (input);

			Assert.That (result, Is.EqualTo (input));
		}

		[Test]
		public void TestManyUnclosedTagsInsideSuppressedElement ()
		{
			const int count = 100000;
			var input = "<x>" + Repeat ("<b>y", count) + Repeat ("</i>", count) + "</x>z";
			var converter = new HtmlToHtml { HtmlTagCallback = SuppressXCallback };

			var result = converter.Convert (input);

			Assert.That (result, Is.EqualTo ("<x></x>z"));
		}

		// Each of these used to hide the <img> tag from the HtmlTagCallback due to tokenizer reconsume bugs.
		[TestCase ("<<img src=x onerror=alert(1)>")]
		[TestCase ("<script>x</scrip</script><img src=x onerror=alert(1)>")]
		[TestCase ("<style>x</styl</style><img src=x onerror=alert(1)>")]
		[TestCase ("<textarea>x</textare</textarea><img src=x onerror=alert(1)>")]
		[TestCase ("<!DOC><img src=x onerror=alert(1)>")]
		[TestCase ("<![CDAT><img src=x onerror=alert(1)>")]
		[TestCase ("<script><!--<script</script><img src=x onerror=alert(1)>")]
		[TestCase ("<script><!--</a <script></script><!--</script><img src=x onerror=alert(1)>-->")]
		[TestCase ("<script><!--<script></a></script></script><img src=x onerror=alert(1)>")]
		[TestCase ("<style/><!--</style><img src=x onerror=alert(1)>-->")]
		[TestCase ("<script/><!--</script><img src=x onerror=alert(1)>-->")]
		[TestCase ("<textarea/><!--</textarea><img src=x onerror=alert(1)>-->")]
		[TestCase ("<![CDATA[ x ><img src=x onerror=alert(1)>]]>")]
		[TestCase ("<svg><style><img src=x onerror=alert(1)></style></svg>")]
		[TestCase ("<math><style><img src=x onerror=alert(1)></style></math>")]
		[TestCase ("<svg><script><img src=x onerror=alert(1)></script></svg>")]
		[TestCase ("<div><svg></div><style><!--</style><img src=x onerror=alert(1)>-->")]
		[TestCase ("<foo><svg></foo><style><!--</style><img src=x onerror=alert(1)>-->")]
		[TestCase ("<svg><p><style><!--</style><img src=x onerror=alert(1)>-->")]
		[TestCase ("<form><svg></form><style><img src=x onerror=alert(1)></style>")]
		[TestCase ("<div><form></div><form><svg></form><style><img src=x onerror=alert(1)></style>")]
		[TestCase ("<svg><![CDATA[]]><img src=x onerror=alert(1)>")]
		public void TestTagCallbackSeesAllTags (string input)
		{
			var converter = new HtmlToHtml {
				HtmlTagCallback = (ctx, writer) => {
					if (ctx.TagId != HtmlTagId.Image)
						ctx.WriteTag (writer, true);
					else
						ctx.DeleteTag = true;
				}
			};

			var result = converter.Convert (input);

			Assert.That (result, Does.Not.Contain ("onerror"));
		}

		// The self-closing flag is ignored on non-void HTML elements, but honored in foreign content.
		[TestCase ("<style/>body { color: red; }</style><p>x</p>", "<p>x</p>")]
		[TestCase ("<script/>alert(1)</script><p>x</p>", "<p>x</p>")]
		[TestCase ("<p><a><object/><p>", "<p><a>")]
		[TestCase ("<object/>hidden</object>visible", "visible")]
		[TestCase ("<frameset/>hidden</frameset>visible", "visible")]
		[TestCase ("<frameset><frameset/>hidden</frameset>still hidden</frameset>visible", "visible")]
		[TestCase ("<svg><object/>visible</svg>", "<svg>visible</svg>")]
		[TestCase ("<math><object/>visible</math>", "<math>visible</math>")]
		public void TestSuppressSelfClosingElement (string input, string expected)
		{
			var converter = new HtmlToHtml {
				HtmlTagCallback = (ctx, writer) => {
					if (ctx.TagId == HtmlTagId.Style || ctx.TagId == HtmlTagId.Script || ctx.TagId == HtmlTagId.Object || ctx.TagId == HtmlTagId.FrameSet) {
						ctx.DeleteTag = true;
						ctx.DeleteEndTag = true;
						ctx.SuppressInnerContent = true;
					} else {
						ctx.WriteTag (writer, true);
					}
				}
			};

			Assert.That (converter.Convert (input), Is.EqualTo (expected));
			Assert.That (converter.Convert (expected), Is.EqualTo (expected), "Convert again");
		}

		// A literal '<' at the end of a data token must not combine with the data that follows dropped markup to form a new tag.
		[TestCase ("<</>c>", false, "&lt;c>")]
		[TestCase ("<<!-- x -->img src=x onerror=alert(1)>", true, "&lt;img src=x onerror=alert(1)>")]
		[TestCase ("<<!-- x -->img>", false, "&lt;<!-- x -->img>")]
		[TestCase ("a <<b>img onerror=alert(1)>", false, "a &lt;img onerror=alert(1)>")]
		public void TestDroppedMarkupDoesNotFormNewTag (string input, bool filterComments, string expected)
		{
			var converter = new HtmlToHtml {
				FilterComments = filterComments,
				HtmlTagCallback = (ctx, writer) => {
					if (ctx.TagId == HtmlTagId.B) {
						ctx.DeleteTag = true;
						ctx.DeleteEndTag = true;
					} else {
						ctx.WriteTag (writer, true);
					}
				}
			};

			Assert.That (converter.Convert (input), Is.EqualTo (expected));
		}

		// "<a href/=javascript:x>" has a valueless "href" attribute followed by an attribute named "=javascript:x". Make sure
		// that the output does not get reparsed as an href attribute with a value of "javascript:x".
		[Test]
		public void TestAttributeNameStartingWithEquals ()
		{
			const string input = "<a href/=javascript:x>y</a>";

			var converter = new HtmlToHtml ();
			Assert.That (converter.Convert (input), Is.EqualTo ("<a href=\"\" =javascript:x>y</a>"));

			converter.HtmlTagCallback = (ctx, writer) => ctx.WriteTag (writer, true);
			Assert.That (converter.Convert (input), Is.EqualTo ("<a href=\"\" =javascript:x>y</a>"));
		}

		// Bogus comments must be written such that they tokenize as the same bogus comment again. In particular,
		// "</" followed by a non-letter used to be written without the '/' which could turn the comment into a tag.
		[TestCase ("</<script x>", "</<script x>")]
		[TestCase ("</ <img src=x>", "</ <img src=x>")]
		[TestCase ("</<s", "</<s>")]
		[TestCase ("<?xml version=\"1.0\"?>", "<?xml version=\"1.0\"?>")]
		[TestCase ("</?x>", "<?x>")]
		[TestCase ("<!DOC>", "<!DOC>")]
		[TestCase ("<!-x>", "<!-x>")]
		public void TestBogusCommentRoundTrip (string input, string expected)
		{
			var converter = new HtmlToHtml ();
			var result = converter.Convert (input);

			Assert.That (result, Is.EqualTo (expected));

			var tokenizer = new HtmlTokenizer (new StringReader (result));
			Assert.That (tokenizer.ReadNextToken (out var token), Is.True);
			Assert.That (token, Is.InstanceOf<HtmlCommentToken> ());
			Assert.That (((HtmlCommentToken) token).IsBogusComment, Is.True);
			Assert.That (tokenizer.ReadNextToken (out _), Is.False);
		}
	}
}
