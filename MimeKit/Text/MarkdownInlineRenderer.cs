//
// MarkdownInline.cs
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
using System.Text;
using System.Globalization;

namespace MimeKit.Text {
	internal struct MarkdownInlineRenderer
	{
		// In the paragraph buffer, LF is a hard break and SOH is a space that
		// may not be used as a wrap point inside a code span, link or image.
		internal const char AtomicSpace = '\u0001';

		[Flags]
		enum Style {
			None = 0,
			Strong = 1,
			Emphasis = 2,
			Strike = 4,
			Link = 8
		}

		enum Flank {
			Word,
			WhiteSpace,
			Punctuation
		}

		readonly struct Edge
		{
			public readonly int Value;
			public readonly Flank Class;

			public Edge (int value, UnicodeCategory category = UnicodeCategory.OtherNotAssigned)
			{
				Value = value;

				if (value == AtomicSpace || value == '\t' || value == '\n' || value == '\r' || value == '\f' || value == ' ' ||
				    category is UnicodeCategory.SpaceSeparator or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator)
					Class = Flank.WhiteSpace;
				else if ((value > ' ' && value < 127 && !IsAsciiAlnum ((char) value)) ||
				         (category >= UnicodeCategory.ConnectorPunctuation && category <= UnicodeCategory.OtherSymbol))
					Class = Flank.Punctuation;
				else
					Class = Flank.Word;
			}

			public int Width {
				get { return Value > 0xffff ? 2 : 1; }
			}
		}

		readonly struct Capture
		{
			public readonly MarkdownNode Node;
			public readonly StringBuilder Parent;
			public readonly Style Style;

			public Capture (MarkdownNode node, StringBuilder parent, Style style)
			{
				Node = node;
				Parent = parent;
				Style = style;
			}
		}

		readonly HtmlToMarkdown options;
		readonly int limit;
		StringBuilder output;
		Capture[]? captures;
		Style active;
		int depth;

		MarkdownInlineRenderer (HtmlToMarkdown options, StringBuilder output)
		{
			this.options = options;
			this.output = output;

			// Final scalar accounting belongs to the block writer, after trimming.
			// Bound unfinished paragraphs and style captures without recounting them.
			limit = (int) Math.Min (int.MaxValue, options.MaxOutputLength * 4L + 16);
		}

		void Reserve (int length)
		{
			if (length > limit - output.Length)
				throw new FormatException ("The Markdown output length limit has been exceeded.");
		}

		void Append (char c)
		{
			Reserve (1);
			output.Append (c);
		}

		void Append (string text)
		{
			Reserve (text.Length);
			output.Append (text);
		}

		void Append (string text, int start, int end)
		{
			Reserve (end - start);
			output.Append (text, start, end - start);
		}

		static bool IsAsciiLetter (char c)
		{
			return (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z');
		}

		static bool IsDigit (char c)
		{
			return c >= '0' && c <= '9';
		}

		static bool IsAsciiAlnum (char c)
		{
			return IsAsciiLetter (c) || IsDigit (c);
		}

		static bool IsHtmlSpace (char c)
		{
			return c == ' ' || c == '\t' || c == '\r' || c == '\n' || c == '\f';
		}

		static bool IsEntityChar (char c)
		{
			return c == '#' || IsAsciiAlnum (c);
		}

		static int WidthAt (string text, int index)
		{
			return char.IsSurrogatePair (text, index) ? 2 : 1;
		}

		static Edge At (string text, int index)
		{
			char c = text[index];

			if (c < 128)
				return new Edge (c);

			int value = char.IsSurrogatePair (text, index) ? char.ConvertToUtf32 (text, index) : c;

			return new Edge (value, CharUnicodeInfo.GetUnicodeCategory (text, index));
		}

		static Edge Before (string text, int end)
		{
			int index = end - 1;

			if (index > 0 && char.IsSurrogatePair (text[index - 1], text[index]))
				index--;

			return At (text, index);
		}

		Edge Before (int end)
		{
			if (end == 0)
				return new Edge ('\n');

			char c = output[end - 1];

			if (c < 128)
				return new Edge (c);

			if (char.IsLowSurrogate (c) && end > 1 && char.IsHighSurrogate (output[end - 2])) {
				int value = char.ConvertToUtf32 (output[end - 2], c);
#if NET8_0_OR_GREATER
				return new Edge (value, Rune.GetUnicodeCategory (new Rune (value)));
#else
				return new Edge (value, CharUnicodeInfo.GetUnicodeCategory (char.ConvertFromUtf32 (value), 0));
#endif
			}

			return new Edge (c, char.GetUnicodeCategory (c));
		}

		bool IsWordStart (int end)
		{
			return end == 0 || output[end - 1] is ' ' or '\n' or AtomicSpace;
		}

		void AppendSpace ()
		{
			if (output.Length == 0 || !IsWordStart (output.Length))
				Append (' ');
		}

		void AppendEntity (int value)
		{
			int divisor = 1;

			while (value / divisor >= 10)
				divisor *= 10;

			Append ("&#");

			do {
				Append ((char) ('0' + value / divisor));
				value %= divisor;
				divisor /= 10;
			} while (divisor != 0);

			Append (';');
		}

		bool EndsInOrderedMarker ()
		{
			int end = output.Length, index = end;

			while (index > 0 && end - index < 9 && IsDigit (output[index - 1]))
				index--;

			return index < end && IsWordStart (index);
		}

		bool EndsInEntityBody ()
		{
			int end = output.Length, index = end;

			while (index > 0 && end - index < 32 && IsEntityChar (output[index - 1]))
				index--;

			return index > 0 && index < end && output[index - 1] == '&';
		}

		static bool StartsEntity (string text, int amp)
		{
			int index = amp + 1;

			while (index < text.Length && index - amp <= 32 && IsEntityChar (text[index]))
				index++;

			return index - amp > 1 && index < text.Length && text[index] == ';';
		}

		int StartOfRun (char c, int end)
		{
			int index;

			for (index = end; index > 0 && end - index < 64; index--) {
				if (output[index - 1] != c)
					return index;
			}

			// A backwards StringBuilder indexer must traverse its linked chunks.
			// Copy increasingly large slices for unusually long runs of escapes.
			for (int size = 128; index > 0; size = (int) Math.Min (2L * size, int.MaxValue)) {
				int count = Math.Min (index, size);
				string slice = output.ToString (index - count, count);

				for (int i = count - 1; i >= 0; i--) {
					if (slice[i] != c)
						return index;

					index--;
				}
			}

			return 0;
		}

		bool EndsInDelimiter ()
		{
			int end = output.Length;

			if (end == 0 || output[end - 1] is not ('*' or '_' or '~'))
				return false;

			char c = output[end - 1];
			int start = StartOfRun (c, end);

			if (((start - StartOfRun ('\\', start)) & 1) != 0)
				return end - start > 1;

			return c == '_' || Before (start).Class == Flank.Punctuation;
		}

		bool EndsInMarker (string mark)
		{
			int start = StartOfRun (mark[0], output.Length);

			return output.Length - start == mark.Length + ((start - StartOfRun ('\\', start)) & 1);
		}

		bool NeedsEscape (char c)
		{
			switch (c) {
			case '\\':
			case '`':
			case '*':
			case '_':
			case '[':
			case ']':
			case '<':
			case '>':
			case '|':
			case '~':
				return true;
			case ';':
				return EndsInEntityBody ();
			case '#':
			case '-':
			case '+':
			case '=':
				return IsWordStart (output.Length);
			case '.':
			case ')':
				return EndsInOrderedMarker ();
			default:
				return false;
			}
		}

		void AppendText (string text)
		{
			for (int i = 0; i < text.Length;) {
				char c = text[i];

				if (IsHtmlSpace (c)) {
					AppendSpace ();

					do {
						i++;
					} while (i < text.Length && IsHtmlSpace (text[i]));
				} else if (c < ' ' || c == 127) {
					AppendEntity (c);
					i++;
				} else {
					int width = WidthAt (text, i);

					if (EndsInDelimiter () && At (text, i) is { Class: Flank.Word } edge) {
						AppendEntity (edge.Value);
					} else {
						if (NeedsEscape (c))
							Append ('\\');
						Append (text, i, i + width);
					}

					i += width;
				}
			}
		}

		void FormatLine (Style style, string text, int start, int end, Edge next, bool plain)
		{
			// Whitespace, including nonbreaking Unicode spaces, cannot open or
			// close an emphasis span. Preserve it outside the delimiters.
			while (start < end) {
				var edge = At (text, start);

				if (edge.Class != Flank.WhiteSpace)
					break;

				if (edge.Value == ' ')
					AppendSpace ();
				else
					Append (text, start, start + edge.Width);

				start += edge.Width;
			}

			if (start == end)
				return;

			int tail = end;
			while (Before (text, tail) is { Class: Flank.WhiteSpace } space)
				tail -= space.Width;

			var last = Before (output.Length);
			if (plain && text.IndexOf ('&', start, tail - start) == -1) {
				// For literal text only, prefer moving punctuation outside an
				// unflankable delimiter to replacing visible letters with entities.
				if (last.Class == Flank.Word && At (text, start).Class == Flank.Punctuation) {
					int word = start;

					while (word < tail && At (text, word) is { Class: not Flank.Word } edge)
						word += edge.Width;

					Append (text, start, word);
					start = word;
					last = Before (output.Length);
				}

				if (tail == end && next.Class == Flank.Word) {
					while (tail > start && Before (text, tail) is { Class: not Flank.Word } edge)
						tail -= edge.Width;
				}

				if (start == tail) {
					Append (text, start, end);
					return;
				}
			}

			var first = At (text, start);
			if (tail < end)
				next = At (text, tail);

			if (first.Class == Flank.Punctuation && last.Class == Flank.Word) {
				output.Length -= last.Width;
				AppendEntity (last.Value);
				last = new Edge (';');
			}

			string mark;
			if (style == Style.Emphasis) {
				bool intraword = last.Class == Flank.Word || next.Class == Flank.Word;

				mark = last.Value != '*' && (intraword || (last.Value == '_' && !EndsInMarker ("_"))) ? "*" : "_";
			} else if (style == Style.Strong) {
				mark = last.Value == '*' && !EndsInMarker ("**") ? "__" : "**";
			} else {
				mark = "~~";
			}

			if (last.Value == '*' && first.Class != Flank.Punctuation && next.Class == Flank.Word && style != Style.Strike) {
				string previous = style == Style.Emphasis ? "**" : "*";

				if (output.Length > previous.Length && EndsInMarker (previous) && Before (output.Length - previous.Length).Class != Flank.Punctuation)
					mark = style == Style.Emphasis ? "*" : "**";
			}

			// Merge adjacent equivalent delimiters instead of emitting an
			// ambiguous sequence (e.g. _one__two_).
			if (last.Value == mark[0] && EndsInMarker (mark))
				output.Length -= mark.Length;
			else
				Append (mark);

			Append (text, start, tail);
			Append (mark);
			Append (text, tail, end);
		}

		void AppendDestination (string url)
		{
			const string Hex = "0123456789ABCDEF";

			for (int i = 0; i < url.Length; i++) {
				char c = url[i];

				if (c <= ' ' || c is '\u007f' or '<' or '>' or '"' or '\\' or '|') {
					Append ('%');
					Append (Hex[c >> 4]);
					Append (Hex[c & 15]);
				} else if (c == '&' && StartsEntity (url, i)) {
					Append ("&amp;");
				} else {
					if (c is '(' or ')')
						Append ('\\');

					Append (c);
				}
			}
		}

		void CloseLink (string url, string? title)
		{
			Append ("](");
			AppendDestination (url);

			if (!string.IsNullOrEmpty (title)) {
				Append (AtomicSpace);
				Append ('"');

				for (int i = 0; i < title.Length; i++) {
					char c = title[i];

					if (c == ' ') {
						Append (AtomicSpace);
					} else if (c < ' ' || c == 127) {
						AppendEntity (c);
					} else if (c == '&' && StartsEntity (title, i)) {
						Append ("&amp;");
					} else {
						if (c is '\\' or '"' or '<' or '>')
							Append ('\\');
						Append (c);
					}
				}

				Append ('"');
			}

			Append (')');
		}

		static bool IsAutoLink (string url)
		{
			if (url.Length == 0 || !IsAsciiLetter (url[0]))
				return false;

			int i = 1;
			while (i < url.Length && (IsAsciiAlnum (url[i]) || url[i] is '+' or '-' or '.'))
				i++;

			if (i < 2 || i > 32 || i == url.Length || url[i++] != ':')
				return false;

			for (; i < url.Length; i++) {
				if (url[i] <= ' ' || url[i] is '\u007f' or '<' or '>' or '\\' or '"' or '|')
					return false;
			}

			return true;
		}

		static bool IsEmail (string address)
		{
			int i = 0;

			while (i < address.Length && (IsAsciiAlnum (address[i]) || ".!#$%&'*+/=?^_`{|}~-".IndexOf (address[i]) >= 0))
				i++;

			if (i == 0 || i == address.Length || address[i++] != '@')
				return false;

			while (i < address.Length) {
				int start = i;

				while (i < address.Length && (IsAsciiAlnum (address[i]) || address[i] == '-'))
					i++;

				if (start == i || i - start > 63 || address[start] == '-' || address[i - 1] == '-')
					return false;

				if (i == address.Length)
					return true;

				if (address[i++] != '.')
					return false;
			}

			return false;
		}

		void AppendAtomicText (string text)
		{
			int start = output.Length;

			AppendText (text);
			output.Replace (' ', AtomicSpace, start, output.Length - start);
		}

		void Image (MarkdownNode node)
		{
			if (options.ImageMode == MarkdownImageMode.Omit)
				return;

			var alt = node.GetAttribute ("alt");
			var src = node.GetAttribute ("src");

			if (options.ImageMode == MarkdownImageMode.Alt || string.IsNullOrEmpty (src)) {
				if (alt != null)
					AppendText (alt);
			} else {
				Append ("![");

				if (alt != null)
					AppendAtomicText (alt);

				CloseLink (src, node.GetAttribute ("title"));
			}
		}

		static MarkdownNode? Following (MarkdownNode root, MarkdownNode node)
		{
			while (node != root) {
				if (node.Next != null)
					return node.Next;

				node = node.Parent!;
			}

			return null;
		}

		void Code (MarkdownNode root)
		{
			bool cr = false, nonspace = false;
			int longest = 0, run = 0;
			var parent = output;

			output = new StringBuilder ();

			for (var node = root.First; node != null; node = node.First ?? Following (root, node)) {
				string? text = node.Name == "br" ? "\n" : node.Text;

				if (text == null)
					continue;

				foreach (char c in text) {
					if (c == '\n' && cr) {
						cr = false;
						continue;
					}

					cr = c == '\r';

					if (c is '\r' or '\n' or ' ') {
						Append (AtomicSpace);
					} else {
						nonspace = true;

						if (c == AtomicSpace)
							Append ("\\x01");
						else
							Append (c);
					}

					run = c == '`' ? run + 1 : 0;
					longest = Math.Max (longest, run);
				}
			}

			var code = output;
			output = parent;

			if (code.Length == 0)
				return;

			if (output.Length > 0 && output[output.Length - 1] == '`')
				AppendSpace ();

			char first = code[0], last = code[code.Length - 1];
			bool pad = first == '`' || last == '`' || (nonspace && first == AtomicSpace && last == AtomicSpace);
			long length = code.Length + 2L * (longest + 1L) + (pad ? 2 : 0);

			if (length > limit - output.Length)
				throw new FormatException ("The Markdown output length limit has been exceeded.");

			output.Append ('`', longest + 1);

			if (pad)
				output.Append (AtomicSpace);

			output.Append (code);

			if (pad)
				output.Append (AtomicSpace);

			output.Append ('`', longest + 1);
		}

		static bool PlainChild (MarkdownNode node)
		{
			return node.First is { Name: null, Next: null };
		}

		bool Enter (MarkdownNode node)
		{
			Style style;

			switch (node.Name) {
			case null:
				AppendText (node.Text!);
				return false;
			case "br":
				if ((active & Style.Link) != 0)
					AppendSpace ();
				else
					Append ('\n');
				return false;
			case "code": case "tt": case "kbd": case "samp":
				Code (node);
				return false;
			case "img":
				Image (node);
				return false;
			case "q":
				Append ('"');
				return true;
			case "strong": case "b":
				style = Style.Strong;
				break;
			case "em": case "i": case "u":
				style = Style.Emphasis;
				break;
			case "del": case "s": case "strike":
				style = Style.Strike;
				break;
			case "a":
				var href = node.GetAttribute ("href");

				if ((active & Style.Link) != 0 || !options.OutputLinkUrls || string.IsNullOrEmpty (href) || (options.SkipFragmentLinks && href[0] == '#'))
					return true;

				var label = node.First == null ? href : PlainChild (node) ? node.First.Text : null;

				if (label != null && string.IsNullOrEmpty (node.GetAttribute ("title")) && IsAutoLink (href) &&
				    (label == href || (href.StartsWith ("mailto:", StringComparison.OrdinalIgnoreCase) && href.Length - 7 == label.Length &&
				                       string.CompareOrdinal (href, 7, label, 0, label.Length) == 0 && IsEmail (label)))) {
					Append ('<');
					Append (label);
					Append ('>');
					return false;
				}

				style = Style.Link;
				break;
			default:
				return true;
			}

			if ((active & style) == 0) {
				captures ??= new Capture[4];
				captures[depth++] = new Capture (node, output, style);
				active |= style;
				output = new StringBuilder ();
			}

			return true;
		}

		void Link (MarkdownNode node, string label)
		{
			string url = node.GetAttribute ("href")!;
			int start = 0, end = label.Length;
			bool trailing = end > 0 && label[end - 1] == ' ';

			if (end > 0 && label[0] == ' ') {
				AppendSpace ();
				start++;
			}

			if (end > start && trailing)
				end--;

			if (output.Length > 0 && output[output.Length - 1] == '!') {
				output.Length--;
				Append ("\\!");
			}

			Append ('[');

			if (start == end) {
				AppendAtomicText (url);
			} else {
				for (int i = start; i < end; i++) {
					if (label[i] is ' ' or '\n') {
						Append (label, start, i);
						Append (AtomicSpace);
						start = i + 1;
					}
				}

				Append (label, start, end);
			}

			CloseLink (url, node.GetAttribute ("title"));

			if (trailing)
				AppendSpace ();
		}

		void Leave (MarkdownNode node)
		{
			if (depth > 0 && captures![depth - 1].Node == node) {
				var capture = captures[--depth];
				var text = output.ToString ();

				output = capture.Parent;
				active &= ~capture.Style;
				captures[depth] = default;

				if (capture.Style == Style.Link) {
					Link (node, text);
					return;
				}

				for (int start = 0; start < text.Length;) {
					int lf = text.IndexOf ('\n', start);
					var following = node.Next?.Text;
					var next = lf == -1 && !string.IsNullOrEmpty (following) ? At (following, 0) : new Edge ('\n');

					FormatLine (capture.Style, text, start, lf == -1 ? text.Length : lf, next, PlainChild (node));

					if (lf == -1)
						break;

					Append ('\n');
					start = lf + 1;
				}
			} else if (node.Name == "q") {
				Append ('"');
			} else if (node.Name == "abbr") {
				var title = node.GetAttribute ("title");

				if (!string.IsNullOrEmpty (title)) {
					AppendSpace ();
					Append ('(');
					AppendText (title);
					Append (')');
				}
			}
		}

		public static void Render (HtmlToMarkdown options, MarkdownNode node, StringBuilder output)
		{
			var renderer = new MarkdownInlineRenderer (options, output);
			var current = node;

			while (true) {
				if (renderer.Enter (current) && current.First != null) {
					current = current.First;
					continue;
				}

				while (true) {
					renderer.Leave (current);

					if (current == node)
						return;

					if (current.Next != null) {
						current = current.Next;
						break;
					}

					current = current.Parent!;
				}
			}
		}
	}
}
