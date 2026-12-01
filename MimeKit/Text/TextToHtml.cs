//
// TextToHtml.cs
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
using System.Collections.Generic;

namespace MimeKit.Text {
	/// <summary>
	/// A text to HTML converter.
	/// </summary>
	/// <remarks>
	/// Each nonempty line is written as a <c>&lt;div dir="auto"&gt;</c> so the renderer can
	/// determine its text direction. Empty lines are written as <c>&lt;br/&gt;</c>.
	/// </remarks>
	/// <example>
	/// <code language="c#" source="Examples\MimeVisitorExamples.cs" region="HtmlPreviewVisitor" />
	/// </example>
	public class TextToHtml : TextConverter
	{
		readonly UrlScanner scanner;

		internal static HtmlAttributeCollection AutoDirection { get; } = new HtmlAttributeCollection (new[] { new HtmlAttribute (HtmlAttributeId.Dir, "auto") });

		/// <summary>
		/// Initialize a new instance of the <see cref="TextToHtml"/> class.
		/// </summary>
		/// <remarks>
		/// Creates a new text to HTML converter.
		/// </remarks>
		public TextToHtml ()
		{
			scanner = new UrlScanner ();

			for (int i = 0; i < UrlPatterns.Count; i++)
				scanner.Add (UrlPatterns[i]);
		}

		/// <summary>
		/// Get the input format.
		/// </summary>
		/// <remarks>
		/// Gets the input format.
		/// </remarks>
		/// <value>The input format.</value>
		public override TextFormat InputFormat {
			get { return TextFormat.Plain; }
		}

		/// <summary>
		/// Get the output format.
		/// </summary>
		/// <remarks>
		/// Gets the output format.
		/// </remarks>
		/// <value>The output format.</value>
		public override TextFormat OutputFormat {
			get { return TextFormat.Html; }
		}

		/// <summary>
		/// Get or set the footer format.
		/// </summary>
		/// <remarks>
		/// Gets or sets the footer format.
		/// </remarks>
		/// <value>The footer format.</value>
		public HeaderFooterFormat FooterFormat {
			get; set;
		}

		/// <summary>
		/// Get or set the header format.
		/// </summary>
		/// <remarks>
		/// Gets or sets the header format.
		/// </remarks>
		/// <value>The header format.</value>
		public HeaderFooterFormat HeaderFormat {
			get; set;
		}

		/// <summary>
		/// Get or set the <see cref="HtmlTagCallback"/> method to use for custom
		/// filtering of HTML tags and content.
		/// </summary>
		/// <remarks>
		/// Get or set the <see cref="HtmlTagCallback"/> method to use for custom
		/// filtering of HTML tags and content.
		/// </remarks>
		/// <value>The html tag callback.</value>
		public HtmlTagCallback? HtmlTagCallback {
			get; set;
		}

		/// <summary>
		/// Get or set whether the converter should only output an HTML fragment.
		/// </summary>
		/// <remarks>
		/// <para>Gets or sets whether the converter should output an entire HTML document or just a fragment
		/// of the HTML body content.</para>
		/// <para>When <see langword="false" />, the output (including the <see cref="TextConverter.Header"/> and
		/// <see cref="TextConverter.Footer"/>) is wrapped in <c>&lt;html&gt;&lt;body&gt;</c> and
		/// <c>&lt;/body&gt;&lt;/html&gt;</c> tags. When <see langword="true" />, these tags are omitted so that
		/// the output can be embedded within another HTML document.</para>
		/// </remarks>
		/// <value><see langword="true" /> if the converter should only output an HTML fragment; otherwise, <see langword="false" />.</value>
		public bool OutputHtmlFragment {
			get; set;
		}

		/// <summary>
		/// Get or set whether to preserve spacing in the rendered HTML.
		/// </summary>
		/// <remarks>
		/// Preserves leading, repeated and trailing spaces using nonbreaking spaces and expands
		/// each tab to four spaces. Single spaces between words remain breakable. This also applies
		/// to plain-text headers and footers, but does not change hyperlink targets.
		/// </remarks>
		/// <value><see langword="true"/> to preserve spacing; otherwise, <see langword="false"/> (the default).</value>
		public bool PreserveWhitespace {
			get; set;
		}

		class TextToHtmlTagContext : HtmlTagContext
		{
			readonly HtmlAttributeCollection attributes;
			bool isEndTag;

			public TextToHtmlTagContext (HtmlTagId tag, HtmlAttribute attr) : base (tag)
			{
				attributes = new HtmlAttributeCollection (new [] { attr });
			}

			public TextToHtmlTagContext (HtmlTagId tag) : base (tag)
			{
				attributes = tag == HtmlTagId.Div ? AutoDirection : HtmlAttributeCollection.Empty;
			}

			public override string TagName {
				get { return TagId.ToHtmlTagName (); }
			}

			public override HtmlAttributeCollection Attributes {
				get { return attributes; }
			}

			public override bool IsEmptyElementTag {
				get { return TagId == HtmlTagId.Br; }
			}

			public override bool IsEndTag {
				get { return isEndTag; }
			}

			public void SetIsEndTag (bool value)
			{
				isEndTag = value;
			}
		}

		static void DefaultHtmlTagCallback (HtmlTagContext tagContext, HtmlWriter htmlWriter)
		{
			tagContext.WriteTag (htmlWriter, true);
		}

		static string Unquote (string line, out int quoteDepth)
		{
			int index = 0;

			quoteDepth = 0;

			if (line.Length == 0 || line[0] != '>')
				return line;

			do {
				quoteDepth++;
				index++;

				if (index < line.Length && line[index] == ' ')
					index++;
			} while (index < line.Length && line[index] == '>');

			return line.Substring (index);
		}

		// Note: suppressed is the index of the element on the stack that suppresses its inner content (or -1 if none do).
		static void PopEndTag (HtmlWriter htmlWriter, HtmlTagCallback callback, List<TextToHtmlTagContext> stack, ref int suppressed)
		{
			var ctx = stack[stack.Count - 1];

			stack.RemoveAt (stack.Count - 1);

			if (suppressed == stack.Count)
				suppressed = -1;

			if (suppressed == -1)
				WriteEndTag (htmlWriter, callback, ctx);
		}

		static void WriteEndTag (HtmlWriter htmlWriter, HtmlTagCallback callback, TextToHtmlTagContext ctx)
		{
			if (ctx.DeleteEndTag)
				return;

			ctx.SetIsEndTag (true);

			if (ctx.InvokeCallbackForEndTag)
				callback (ctx, htmlWriter);
			else
				ctx.WriteTag (htmlWriter);
		}

		void WriteVisibleText (HtmlWriter htmlWriter, char[] content, int index, int count)
		{
			if (PreserveWhitespace) {
				int end = index + count;
				bool lastWasSpace = index == 0;

				for (int i = index; i < end; i++) {
					char c = content[i];

					if (c == '\t' || (c == ' ' && (lastWasSpace || i == content.Length - 1))) {
						if (i > index)
							htmlWriter.WriteText (content, index, i - index);

						htmlWriter.WriteText (c == '\t' ? "\u00a0\u00a0\u00a0\u00a0" : "\u00a0");
						index = i + 1;
						lastWasSpace = false;
					} else {
						lastWasSpace = c == ' ';
					}
				}

				count = end - index;
			}

			if (count > 0)
				htmlWriter.WriteText (content, index, count);
		}

		void WriteText (HtmlWriter htmlWriter, HtmlTagCallback callback, string text)
		{
			var content = text.ToCharArray ();
			int endIndex = content.Length;
			int startIndex = 0;
			int count;

			do {
				count = endIndex - startIndex;

				if (scanner.Scan (content, startIndex, count, out var match)) {
					count = match.EndIndex - match.StartIndex;

					if (match.StartIndex > startIndex) {
						// write everything up to the match
						WriteVisibleText (htmlWriter, content, startIndex, match.StartIndex - startIndex);
					}

					var href = match.Prefix + new string (content, match.StartIndex, count);
					var ctx = new TextToHtmlTagContext (HtmlTagId.A, new HtmlAttribute (HtmlAttributeId.Href, href));
					callback (ctx, htmlWriter);

					if (!ctx.SuppressInnerContent)
						WriteVisibleText (htmlWriter, content, match.StartIndex, count);

					WriteEndTag (htmlWriter, callback, ctx);

					startIndex = match.EndIndex;
				} else {
					WriteVisibleText (htmlWriter, content, startIndex, count);
					break;
				}
			} while (startIndex < endIndex);
		}

		/// <summary>
		/// Convert the contents of <paramref name="reader"/> from the <see cref="InputFormat"/> to the
		/// <see cref="OutputFormat"/> and uses the <paramref name="writer"/> to write the resulting text.
		/// </summary>
		/// <remarks>
		/// Converts the contents of <paramref name="reader"/> from the <see cref="InputFormat"/> to the
		/// <see cref="OutputFormat"/> and uses the <paramref name="writer"/> to write the resulting text.
		/// </remarks>
		/// <param name="reader">The text reader.</param>
		/// <param name="writer">The text writer.</param>
		/// <exception cref="System.ArgumentNullException">
		/// <para><paramref name="reader"/> is <see langword="null"/>.</para>
		/// <para>-or-</para>
		/// <para><paramref name="writer"/> is <see langword="null"/>.</para>
		/// </exception>
		public override void Convert (TextReader reader, TextWriter writer)
		{
			if (reader is null)
				throw new ArgumentNullException (nameof (reader));

			if (writer is null)
				throw new ArgumentNullException (nameof (writer));

			if (!OutputHtmlFragment)
				writer.Write ("<html><body>");

			if (!string.IsNullOrEmpty (Header)) {
				if (HeaderFormat == HeaderFooterFormat.Text) {
					var converter = new TextToHtml { OutputHtmlFragment = true, PreserveWhitespace = PreserveWhitespace };

					using (var sr = new StringReader (Header))
						converter.Convert (sr, writer);
				} else {
					writer.Write (Header);
				}
			}

			using (var htmlWriter = new HtmlWriter (writer, true)) {
				var callback = HtmlTagCallback ?? DefaultHtmlTagCallback;
				var stack = new List<TextToHtmlTagContext> ();
				int currentQuoteDepth = 0;
				int suppressed = -1;
				TextToHtmlTagContext ctx;
				string? line;

				while ((line = reader.ReadLine ()) != null) {
					line = Unquote (line, out int quoteDepth);

					while (currentQuoteDepth < quoteDepth) {
						ctx = new TextToHtmlTagContext (HtmlTagId.BlockQuote);

						if (suppressed == -1) {
							callback (ctx, htmlWriter);

							if (ctx.SuppressInnerContent)
								suppressed = stack.Count;
						}

						currentQuoteDepth++;
						stack.Add (ctx);
					}

					while (quoteDepth < currentQuoteDepth) {
						PopEndTag (htmlWriter, callback, stack, ref suppressed);
						currentQuoteDepth--;
					}

					if (suppressed != -1)
						continue;

					ctx = new TextToHtmlTagContext (line.Length == 0 ? HtmlTagId.Br : HtmlTagId.Div);
					callback (ctx, htmlWriter);

					if (line.Length > 0) {
						if (!ctx.SuppressInnerContent)
							WriteText (htmlWriter, callback, line);

						WriteEndTag (htmlWriter, callback, ctx);
					}
				}

				while (stack.Count > 0)
					PopEndTag (htmlWriter, callback, stack, ref suppressed);

				htmlWriter.Flush ();
			}

			if (!string.IsNullOrEmpty (Footer)) {
				if (FooterFormat == HeaderFooterFormat.Text) {
					var converter = new TextToHtml { OutputHtmlFragment = true, PreserveWhitespace = PreserveWhitespace };

					using (var sr = new StringReader (Footer))
						converter.Convert (sr, writer);
				} else {
					writer.Write (Footer);
				}
			}

			if (!OutputHtmlFragment)
				writer.Write ("</body></html>");
		}
	}
}
