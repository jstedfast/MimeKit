//
// HtmlToMarkdown.cs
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

namespace MimeKit.Text {
	/// <summary>
	/// Specifies how HTML images are represented in Markdown.
	/// </summary>
	/// <remarks>
	/// Use <see cref="HtmlToMarkdown.ImageMode"/> to choose whether to include an image,
	/// keep only its alternative text, or omit it.
	/// </remarks>
	public enum MarkdownImageMode {
		/// <summary>
		/// Write a Markdown image with its destination and alternative text.
		/// </summary>
		Markdown,

		/// <summary>
		/// Write only the alternative text.
		/// </summary>
		Alt,

		/// <summary>
		/// Omit the image and its alternative text.
		/// </summary>
		Omit
	}

	/// <summary>
	/// Specifies how explicit HTML line breaks are represented in Markdown prose.
	/// </summary>
	/// <remarks>
	/// Use <see cref="HtmlToMarkdown.HardBreak"/> to choose the Markdown syntax for
	/// a <c>&lt;br&gt;</c> element. This does not affect soft wrapping.
	/// </remarks>
	public enum MarkdownHardBreak {
		/// <summary>
		/// Write a backslash before the newline.
		/// </summary>
		Backslash,

		/// <summary>
		/// Write two spaces before the newline.
		/// </summary>
		TwoSpaces
	}

	/// <summary>
	/// An HTML to Markdown converter.
	/// </summary>
	/// <remarks>
	/// <para>Converts HTML documents or fragments into CommonMark with GitHub Flavored Markdown tables and strikethrough.
	/// Unsupported styling is discarded. Links and image destinations are neither resolved nor
	/// fetched; callers must apply their own URI policy before rendering or opening them.</para>
	/// <para>Generated lines end in LF. An empty body produces no output; a nonempty body ends
	/// in a newline. The inherited header and footer are verbatim Markdown outside the body limits.</para>
	/// </remarks>
	public class HtmlToMarkdown : TextConverter
	{
		int maxElementDepth = HtmlTokenizer.DefaultMaxElementDepth;
		int maxOutputLength = 64 * 1024 * 1024;
		int maxInputLength = 16 * 1024 * 1024;
		int maxLineLength = 78;
		MarkdownImageMode imageMode;
		MarkdownHardBreak hardBreak;

		/// <summary>
		/// Initialize a new instance of the <see cref="HtmlToMarkdown"/> class.
		/// </summary>
		/// <remarks>
		/// Creates an HTML to Markdown converter with the default conversion options.
		/// </remarks>
		public HtmlToMarkdown ()
		{
		}

		/// <summary>
		/// Get the input format.
		/// </summary>
		/// <remarks>
		/// The converter accepts HTML documents and fragments.
		/// </remarks>
		/// <value><see cref="TextFormat.Html"/>.</value>
		public override TextFormat InputFormat {
			get { return TextFormat.Html; }
		}

		/// <summary>
		/// Get the output format.
		/// </summary>
		/// <remarks>
		/// The converter writes Markdown text.
		/// </remarks>
		/// <value><see cref="TextFormat.Markdown"/>.</value>
		public override TextFormat OutputFormat {
			get { return TextFormat.Markdown; }
		}

		/// <summary>
		/// Get or set the line length used to wrap prose.
		/// </summary>
		/// <remarks>
		/// <para>Wrapping counts indentation and Markdown syntax. Headings, code, table rows and
		/// indivisible inline constructs may exceed the target length.</para>
		/// <para>The default value is <c>78</c>.</para>
		/// </remarks>
		/// <value>The target line length in Unicode scalar values, or <c>0</c> to disable wrapping.</value>
		/// <exception cref="System.ArgumentOutOfRangeException">
		/// <paramref name="value"/> is less than <c>0</c>.
		/// </exception>
		public int MaxLineLength {
			get { return maxLineLength; }
			set {
				if (value < 0)
					throw new ArgumentOutOfRangeException (nameof (value));

				maxLineLength = value;
			}
		}

		/// <summary>
		/// Get or set whether link destinations should be included in the output.
		/// </summary>
		/// <remarks>
		/// <para>When disabled, only the link label is written. Image destinations are controlled
		/// separately by <see cref="ImageMode"/>.</para>
		/// <para>The default value is <see langword="true"/>.</para>
		/// </remarks>
		/// <value><see langword="true"/> to include link destinations; otherwise, <see langword="false"/>.</value>
		public bool OutputLinkUrls { get; set; } = true;

		/// <summary>
		/// Get or set whether to omit fragment-only link destinations.
		/// </summary>
		/// <remarks>
		/// <para>When enabled, a link to a fragment such as <c>#section</c> is rendered as its label.
		/// This setting has no effect when <see cref="OutputLinkUrls"/> is disabled.</para>
		/// <para>The default value is <see langword="true"/>.</para>
		/// </remarks>
		/// <value><see langword="true"/> to omit fragment-only destinations; otherwise, <see langword="false"/>.</value>
		public bool SkipFragmentLinks { get; set; } = true;

		/// <summary>
		/// Get or set how images are rendered.
		/// </summary>
		/// <remarks>
		/// The default is <see cref="MarkdownImageMode.Markdown"/>. In this mode an image
		/// without a destination contributes only its alternative text, if present.
		/// </remarks>
		/// <value>The image rendering mode.</value>
		/// <exception cref="System.ArgumentOutOfRangeException">
		/// <paramref name="value"/> is not a valid <see cref="MarkdownImageMode"/>.
		/// </exception>
		public MarkdownImageMode ImageMode {
			get { return imageMode; }
			set {
				if (value < MarkdownImageMode.Markdown || value > MarkdownImageMode.Omit)
					throw new ArgumentOutOfRangeException (nameof (value));

				imageMode = value;
			}
		}

		/// <summary>
		/// Get or set the syntax used for hard line breaks.
		/// </summary>
		/// <remarks>
		/// The default is <see cref="MarkdownHardBreak.Backslash"/>. A literal <c>&lt;br&gt;</c>
		/// is used inside headings and table cells, and where the selected syntax would not
		/// produce a hard break, such as at the end of a paragraph.
		/// </remarks>
		/// <value>The hard line break style.</value>
		/// <exception cref="System.ArgumentOutOfRangeException">
		/// <paramref name="value"/> is not a valid <see cref="MarkdownHardBreak"/>.
		/// </exception>
		public MarkdownHardBreak HardBreak {
			get { return hardBreak; }
			set {
				if (value != MarkdownHardBreak.Backslash && value != MarkdownHardBreak.TwoSpaces)
					throw new ArgumentOutOfRangeException (nameof (value));

				hardBreak = value;
			}
		}

		/// <summary>
		/// Get or set the maximum element depth.
		/// </summary>
		/// <remarks>
		/// <para>Repeated nested elements are counted separately. Lists and tables also have a
		/// combined nesting limit of <c>128</c>. Exceeding either limit throws a <see cref="FormatException"/>.</para>
		/// <para>The default value is <c>4096</c>.</para>
		/// </remarks>
		/// <value>The maximum number of open HTML elements.</value>
		/// <exception cref="System.ArgumentOutOfRangeException">
		/// <paramref name="value"/> is less than <c>1</c>.
		/// </exception>
		public int MaxElementDepth {
			get { return maxElementDepth; }
			set {
				if (value < 1)
					throw new ArgumentOutOfRangeException (nameof (value));

				maxElementDepth = value;
			}
		}

		/// <summary>
		/// Get or set the maximum input length.
		/// </summary>
		/// <remarks>
		/// <para>The input length includes markup and suppressed content. Exceeding the limit
		/// throws a <see cref="FormatException"/>.</para>
		/// <para>The default value is <c>16777216</c>.</para>
		/// </remarks>
		/// <value>The maximum input length in Unicode scalar values.</value>
		/// <exception cref="System.ArgumentOutOfRangeException">
		/// <paramref name="value"/> is less than <c>1</c>.
		/// </exception>
		public int MaxInputLength {
			get { return maxInputLength; }
			set {
				if (value < 1)
					throw new ArgumentOutOfRangeException (nameof (value));

				maxInputLength = value;
			}
		}

		/// <summary>
		/// Get or set the maximum output length.
		/// </summary>
		/// <remarks>
		/// <para>The output length includes generated Markdown syntax, indentation and line endings,
		/// but excludes the literal header and footer. Exceeding the limit throws a <see cref="FormatException"/>.</para>
		/// <para>The default value is <c>67108864</c>.</para>
		/// </remarks>
		/// <value>The maximum rendered body length in Unicode scalar values.</value>
		/// <exception cref="System.ArgumentOutOfRangeException">
		/// <paramref name="value"/> is less than <c>1</c>.
		/// </exception>
		public int MaxOutputLength {
			get { return maxOutputLength; }
			set {
				if (value < 1)
					throw new ArgumentOutOfRangeException (nameof (value));

				maxOutputLength = value;
			}
		}

		sealed class ScalarLimitedReader : TextReader
		{
			readonly TextReader source;
			bool pendingSurrogate;
			int remaining;

			public ScalarLimitedReader (TextReader source, int limit)
			{
				this.source = source;
				remaining = limit;
			}

			public override int Read (char[] buffer, int index, int count)
			{
				if (count == 0)
					return 0;

				int nread = source.Read (buffer, index, Math.Min (count, Math.Max (1, remaining)));

				for (int i = index; i < index + nread; i++) {
					char c = buffer[i];

					if (pendingSurrogate != char.IsLowSurrogate (c))
						throw new FormatException ("Invalid surrogate in HTML input.");

					if (!pendingSurrogate && remaining-- == 0)
						throw new FormatException ("The HTML input length limit has been exceeded.");

					pendingSurrogate = char.IsHighSurrogate (c);
				}

				if (nread == 0 && pendingSurrogate)
					throw new FormatException ("Invalid surrogate in HTML input.");

				return nread;
			}
		}

		/// <summary>
		/// Convert HTML to Markdown.
		/// </summary>
		/// <remarks>
		/// Reads HTML from <paramref name="reader"/> and writes Markdown to <paramref name="writer"/>,
		/// leaving both open. If conversion fails, the writer may already contain partial output.
		/// </remarks>
		/// <param name="reader">The HTML reader.</param>
		/// <param name="writer">The Markdown writer.</param>
		/// <exception cref="System.ArgumentNullException">
		/// <para><paramref name="reader"/> is <see langword="null"/>.</para>
		/// <para>-or-</para>
		/// <para><paramref name="writer"/> is <see langword="null"/>.</para>
		/// </exception>
		/// <exception cref="System.FormatException">
		/// The HTML contains invalid character data, or a limit on input length, output length,
		/// nesting, working storage or formatting recovery was exceeded.
		/// </exception>
		/// <exception cref="System.IO.IOException">
		/// An I/O error occurred while reading the HTML or writing the Markdown.
		/// </exception>
		public override void Convert (TextReader reader, TextWriter writer)
		{
			if (reader is null)
				throw new ArgumentNullException (nameof (reader));

			if (writer is null)
				throw new ArgumentNullException (nameof (writer));

			if (!string.IsNullOrEmpty (Header))
				writer.Write (Header);

			using var limited = new ScalarLimitedReader (reader, MaxInputLength);
			var root = new MarkdownTree (MaxElementDepth, MaxInputLength).Read (limited);

			MarkdownBlocks.Render (this, root, writer);

			if (!string.IsNullOrEmpty (Footer))
				writer.Write (Footer);
		}
	}
}
