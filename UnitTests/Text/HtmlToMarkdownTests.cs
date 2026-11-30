//
// HtmlToMarkdownTests.cs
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
	public class HtmlToMarkdownTests
	{
		[TestCase ("<strong>bold</strong> <em>italic</em> <del>gone</del>", "**bold** _italic_ ~~gone~~\n")]
		[TestCase ("<b>bold <i>both</b> italic</i>", "**bold _both_** _italic_\n")]
		[TestCase ("<b>before<p>strong</b> after</p>", "**before**\n\n**strong** after\n")]
		[TestCase ("<p><b>x<p>y</b>", "**x**\n\n**y**\n")]
		[TestCase ("<p><em>one<div>two</div>three</em>", "_one_\n\n_two_\n\n_three_\n")]
		[TestCase ("<h1>Title</h2>plain", "# Title\n\nplain\n")]
		[TestCase ("<b> </b>", "")]
		[TestCase ("a<u>b</u>c", "a*b*c\n")]
		[TestCase ("a<b>!</b>\u00e9", "a!\u00e9\n")]
		[TestCase ("<i>a</i><em>b</em>", "_ab_\n")]
		[TestCase ("<h3>Head</h3><hr><p>tail</p>", "### Head\n\n---\n\ntail\n")]
		[TestCase ("# [a] **b** &lt;x&gt;", "\\# \\[a\\] \\*\\*b\\*\\* \\<x\\>\n")]
		[TestCase ("<a href='path' title='my title'><b>label</b></a> <a href='#s'>one</a>", "[**label**](path \"my title\") one\n")]
		[TestCase ("<a href='/relative (path)&amp;x&quot;y'>x</a>", "[x](/relative%20\\(path\\)&x%22y)\n")]
		[TestCase ("<a href='https://example.com'>https://example.com</a>", "<https://example.com>\n")]
		[TestCase ("<a href='path'></a>", "[path](path)\n")]
		[TestCase ("<a href='path'><div>label</div></a>", "[label](path)\n")]
		[TestCase ("<a href='x' title='a&#10;b&quot;c'>ok</a>", "[ok](x \"a&#10;b\\\"c\")\n")]
		[TestCase ("<a href='target'><img src='cid:a' alt='pic'></a> <img src='b'>", "[![pic](cid:a)](target) ![](b)\n")]
		[TestCase ("<code>a``b` c</code>", "```a``b` c```\n")]
		[TestCase ("<blockquote><blockquote><pre>\r\n```\rx\t`</pre></blockquote></blockquote>", ">> ````\n>> ```\n>> x\t`\n>> ````\n")]
		[TestCase ("<pre><code class='language-c'>\nexample\n</code></pre>", "```c\n\nexample\n```\n")]
		[TestCase ("<pre><!-- note -->\nexample\n</pre>", "```\n\nexample\n```\n")]
		[TestCase ("<ul><li>a<ol start=3><li>x</ol>b<li>c</ul>", "- a\n\n  3. x\n\n  b\n- c\n")]
		[TestCase ("<blockquote><ol><li><pre>x</pre></ol></blockquote>", "> 1. ```\n>    x\n>    ```\n")]
		[TestCase ("<ol reversed><li>two<li>one</ol>", "- 2\\. two\n- 1\\. one\n")]
		[TestCase ("<ol start=1000000000><li>item</ol>", "- 1000000000\\. item\n")]
		[TestCase ("<table><caption>Price</caption><tr><td>A|B<td><code>a|b</code><tr><td>c<br>d<td>e</table>",
			"Price\n\n|  |  |\n| --- | --- |\n| A\\|B | `a\\|b` |\n| c<br>d | e |\n")]
		[TestCase ("<table><tr><td colspan=2>one<table><tr><td>nested</table>two</table>",
			"Row 1:\n- Cell 1 (colspan 2):\n\n  one\n\n  |  |\n  | --- |\n  | nested |\n\n  two\n")]
		[TestCase ("<dl><dt><abbr title='long form'>ABC</abbr><dd><q>words</q></dl>", "ABC (long form)\n\n: \"words\"\n")]
		[TestCase ("<p hidden>bad<p><script>no</script><title>no</title><template>no</template>yes<b", "yes\n")]
		[TestCase ("<svg><text>A &amp; B</text></svg>", "A & B\n")]
		[TestCase ("<bloc\u212aquote><B>x</b></bloc\u212aquote>", "**x**\n")]
		[TestCase ("<p>before</p><!--\0--><p>after</p>", "before\n\nafter\n")]
		[TestCase ("<h2>a<br>b</h2>last<br>", "## a<br>b\n\nlast<br>\n")]
		[TestCase ("a<br>b", "a\\\nb\n")]
		public void TestConvert (string html, string expected)
		{
			Assert.That (new HtmlToMarkdown ().Convert (html), Is.EqualTo (expected));
		}

		[Test]
		public void TestOptions ()
		{
			var converter = new HtmlToMarkdown { SkipFragmentLinks = false };
			Assert.That (converter.Convert ("<a href='#s'>one</a>"), Is.EqualTo ("[one](#s)\n"));

			converter.OutputLinkUrls = false;
			converter.ImageMode = MarkdownImageMode.Alt;
			Assert.That (converter.Convert ("<a href='x'><img src='cid:a' alt='picture'></a>"), Is.EqualTo ("picture\n"));

			converter.ImageMode = MarkdownImageMode.Omit;
			Assert.That (converter.Convert ("a<img src='x' alt='ignored'>b"), Is.EqualTo ("ab\n"));

			converter.HardBreak = MarkdownHardBreak.TwoSpaces;
			Assert.That (converter.Convert ("a<br>b"), Is.EqualTo ("a  \nb\n"));
		}

		[TestCase (4, "\U0001f600 \U0001f600\U0001f600 #x more", "\U0001f600 \U0001f600\U0001f600\n\\#x\nmore\n")]
		[TestCase (2, "x <code>a b</code> y", "x\n`a b`\ny\n")]
		[TestCase (0, "\u00e9 \u00e9\u00e9 #x more", "\u00e9 \u00e9\u00e9 \\#x more\n")]
		public void TestWrapping (int width, string html, string expected)
		{
			Assert.That (new HtmlToMarkdown { MaxLineLength = width }.Convert (html), Is.EqualTo (expected));
		}

		[Test]
		public void TestLimits ()
		{
			const string html = "<table><tr><td>x</table>";
			const string table = "|  |\n| --- |\n| x |\n";
			var converter = new HtmlToMarkdown {
				MaxOutputLength = table.Length
			};

			Assert.That (converter.Convert (html), Is.EqualTo (table));

			converter.MaxOutputLength--;
			Assert.Throws<FormatException> (() => converter.Convert (html));
			Assert.Throws<FormatException> (() => converter.Convert ("a\0b"));

			converter.MaxElementDepth = 2;
			Assert.That (converter.Convert ("<b><i>x</i></b>"), Is.EqualTo ("**_x_**\n"));
			Assert.Throws<FormatException> (() => converter.Convert ("<b><i><u>x"));

			converter.Header = "# head\n";
			converter.Footer = "*end*";
			converter.MaxOutputLength = 3;
			converter.MaxInputLength = 2;

			Assert.That (converter.Convert ("\U0001f600\U0001f600"), Is.EqualTo ("# head\n\U0001f600\U0001f600\n*end*"));
			Assert.Throws<FormatException> (() => converter.Convert ("\U0001f600\U0001f600x"));
			Assert.Throws<FormatException> (() => converter.Convert ("<!-- -->"));
			Assert.Throws<FormatException> (() => converter.Convert ("**"));
			Assert.That (converter.Convert ("*"), Is.EqualTo ("# head\n\\*\n*end*"));
		}

		[Test]
		public void TestDeepNesting ()
		{
			var converter = new HtmlToMarkdown ();
			var html = string.Concat (Enumerable.Repeat ("<div><blockquote>", 1000)) + "a" +
				string.Concat (Enumerable.Repeat ("</blockquote></div>", 1000));

			Assert.That (converter.Convert (html), Is.EqualTo (new string ('>', 1000) + " a\n"));
			Assert.Throws<FormatException> (() => converter.Convert (string.Concat (Enumerable.Repeat ("<ul><li>", 129)) + "x"));
		}

		[Test]
		public void TestStreams ()
		{
			using var input = new MemoryStream ();

			input.WriteByte (0);
			input.Write (Encoding.Unicode.GetPreamble ());
			input.Write (Encoding.Unicode.GetBytes ("<b>\u00e9</b>"));
			input.Position = 1;

			using var output = new MemoryStream ();

			output.WriteByte ((byte) ':');

			var converter = new HtmlToMarkdown {
				DetectEncodingFromByteOrderMark = true,
				OutputEncoding = new UTF8Encoding (false)
			};

			converter.Convert (input, output);

			Assert.That (input.Position, Is.EqualTo (input.Length));
			Assert.That (output.Position, Is.EqualTo (output.Length));
			Assert.That (Encoding.UTF8.GetString (output.ToArray ()), Is.EqualTo (":**\u00e9**\n"));
		}
	}
}
