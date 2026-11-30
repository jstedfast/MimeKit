//
// MarkdownBlocks.cs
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
using System.Text;
using System.Globalization;
using System.Collections.Generic;

namespace MimeKit.Text {
	internal sealed class MarkdownBlocks
	{
		const int MaxLayoutDepth = 128;

		sealed class Prefix
		{
			public readonly string? Marker;
			public readonly int Indent;
			public bool Fresh = true;

			public Prefix (string? marker, int indent)
			{
				Marker = marker;
				Indent = indent;
			}
		}

		struct Group
		{
			public readonly bool IsItem, Prefixed;
			public readonly int Initial;
			public MarkdownNode? Next;
			public int Before, GapDepth;

			public Group (MarkdownNode parent, int initial, bool prefixed)
			{
				IsItem = parent.Name == "li";
				Prefixed = prefixed;
				Initial = initial;
				Next = parent.First;
				Before = -1;
				GapDepth = 0;
			}
		}

		readonly List<Prefix> prefixes = new List<Prefix> ();
		readonly char[] buffer = new char[8192];
		readonly HtmlToMarkdown options;
		readonly TextWriter writer;
		int buffered, length, lines, depth;
		int gapDepth = -1, listEnd = -1, listLevel;
		char listMarker;

		MarkdownBlocks (HtmlToMarkdown options, TextWriter writer)
		{
			this.options = options;
			this.writer = writer;
		}

		static bool IsHeading (string? name)
		{
			return name != null && name.Length == 2 && name[0] == 'h' && name[1] >= '1' && name[1] <= '6';
		}

		internal static bool IsBlock (string? name)
		{
			return name is "address" or "article" or "aside" or "blockquote" or "body" or "caption" or "center" or
				"col" or "colgroup" or "dd" or "details" or "dialog" or "dir" or "div" or "dl" or "dt" or
				"fieldset" or "figcaption" or "figure" or "footer" or "form" or "header" or "hgroup" or
				"hr" or "html" or "legend" or "li" or "listing" or "main" or "menu" or "nav" or "ol" or
				"p" or "plaintext" or "pre" or "section" or "summary" or "table" or "tbody" or "td" or
				"textarea" or "tfoot" or "th" or "thead" or "tr" or "ul" or "xmp" || IsHeading (name);
		}

		static bool IsList (string? name)
		{
			return name is "ol" or "ul" or "dir" or "menu";
		}

		static bool IsPreformatted (string? name)
		{
			return name is "pre" or "listing" or "plaintext" or "textarea" or "xmp";
		}

		static bool IsSpace (char c)
		{
			return c is ' ' or '\r' or '\n' or '\t' or '\f';
		}

		static bool IsWhitespace (MarkdownNode node)
		{
			if (node.Text == null)
				return false;

			foreach (char c in node.Text) {
				if (!IsSpace (c))
					return false;
			}

			return true;
		}

		void CheckAvailable (long count)
		{
			if (count > options.MaxOutputLength - length)
				throw new FormatException ("The Markdown output length limit has been exceeded.");
		}

		void Flush ()
		{
			if (buffered > 0) {
				writer.Write (buffer, 0, buffered);
				buffered = 0;
			}
		}

		void Append (char c)
		{
			if (buffered == buffer.Length)
				Flush ();

			buffer[buffered++] = c;
		}

		void WriteAscii (string text)
		{
			CheckAvailable (text.Length);
			length += text.Length;

			if (text.Length > buffer.Length - buffered) {
				Flush ();

				if (text.Length >= buffer.Length) {
					writer.Write (text);
					return;
				}
			}

			text.CopyTo (0, buffer, buffered, text.Length);
			buffered += text.Length;
		}

		void Repeat (char c, long count)
		{
			CheckAvailable (count);
			length += (int) count;

			for (int i = 0; i < (int) count; i++)
				Append (c);
		}

		void Write (char[] text, int start, int end)
		{
			int count = end - start, scalars = count;

			for (int i = start + 1; i < end; i++) {
				if (char.IsSurrogatePair (text[i - 1], text[i]))
					scalars--;
			}

			CheckAvailable (scalars);
			length += scalars;

			if (count > buffer.Length - buffered) {
				Flush ();

				if (count >= buffer.Length) {
					writer.Write (text, start, count);
					return;
				}
			}

			Array.Copy (text, start, buffer, buffered, count);
			buffered += count;
		}

		void Separate ()
		{
			if (lines != 0 && (gapDepth < 0 || prefixes.Count < gapDepth))
				gapDepth = prefixes.Count;
		}

		void PopPrefix ()
		{
			prefixes.RemoveAt (prefixes.Count - 1);
			gapDepth = Math.Min (gapDepth, prefixes.Count);
		}

		// Defer spaces until the next non-space: blank lines keep quote or fresh
		// list markers but never trailing spaces. Consecutive quotes share one space.
		void WritePrefix (int levels, bool consume, bool blank)
		{
			long spaces = 0;
			bool quote = false;

			for (int i = 0; i < levels; i++) {
				var prefix = prefixes[i];

				if (prefix.Marker == null) {
					Repeat (' ', spaces);
					WriteAscii (">");
					spaces = 0;
					quote = true;
				} else {
					if (quote)
						spaces++;

					if (prefix.Fresh && consume) {
						Repeat (' ', spaces);
						WriteAscii (prefix.Marker);
						spaces = 1;
						prefix.Fresh = false;
					} else {
						spaces += prefix.Indent;
					}

					quote = false;
				}
			}

			if (!blank)
				Repeat (' ', spaces + (quote ? 1 : 0));
		}

		int BeginLine (bool blank = false)
		{
			if (gapDepth != -1) {
				WritePrefix (gapDepth, false, true);
				WriteAscii ("\n");
				gapDepth = -1;
			}

			int start = length;

			WritePrefix (prefixes.Count, true, blank);

			return length - start;
		}

		void EndLine ()
		{
			WriteAscii ("\n");
			lines++;
		}

		void WriteLine (string ascii)
		{
			BeginLine (ascii.Length == 0);
			WriteAscii (ascii);
			EndLine ();
		}

		char[] GetInlines (MarkdownNode? first, MarkdownNode? stop)
		{
			var text = new StringBuilder ();

			for (var node = first; node != stop; node = node!.Next) {
				MarkdownInlineRenderer.Render (options, node!, text);

				// Two UTF-16 units per scalar, less two trimmable outer spaces.
				CheckAvailable (text.Length / 2 - 2);
			}

			var chars = new char[text.Length];
			text.CopyTo (0, chars, 0, chars.Length);

			return chars;
		}

		void RenderParagraph (MarkdownNode first, MarkdownNode? stop)
		{
			var text = GetInlines (first, stop);
			bool twoSpaces = options.HardBreak == MarkdownHardBreak.TwoSpaces;
			bool open = false, join = false;
			int column = 0, i = 0;

			while (i < text.Length) {
				if (text[i] == ' ') {
					i++;
					continue;
				}

				if (text[i] == '\n') {
					int next = ++i;

					while (next < text.Length && text[next] == ' ')
						next++;

					if (!open)
						column = BeginLine ();

					// Markdown break syntax cannot end a paragraph. Two spaces
					// are also insufficient on a line without preceding text.
					if (next == text.Length || (twoSpaces && (!open || join))) {
						WriteAscii ("<br>");
						column += 4;
						open = join = true;
						i = next;
					} else {
						WriteAscii (twoSpaces ? "  " : "\\");
						EndLine ();
						open = join = false;
					}

					continue;
				}

				int start = i, chars = 0;

				while (i < text.Length && text[i] != ' ' && text[i] != '\n') {
					if (text[i] == MarkdownInlineRenderer.AtomicSpace)
						text[i] = ' ';

					if (i == start || !char.IsSurrogatePair (text[i - 1], text[i]))
						chars++;

					i++;
				}

				if (open && !join && options.MaxLineLength != 0 && (long) column + chars + 1 > options.MaxLineLength) {
					EndLine ();
					open = false;
				}

				if (!open) {
					column = BeginLine ();
					open = true;
				} else if (!join) {
					WriteAscii (" ");
					column++;
				}

				Write (text, start, i);
				column += chars;
				join = false;
			}

			if (open)
				EndLine ();
		}

		static void Trim (char[] text, out int start, out int end)
		{
			start = 0;
			end = text.Length;

			while (start < end && text[start] == ' ')
				start++;

			while (start < end && text[end - 1] == ' ')
				end--;
		}

		// Headings and table cells occupy one physical line; only generated
		// hard breaks become HTML. In GFM, even code span pipes need escaping.
		void WriteSingleLine (char[] text, int start, int end, bool cell)
		{
			bool oddSlash = false;

			for (int i = start; i < end; i++) {
				char c = text[i];

				if (c == '\n') {
					Write (text, start, i);
					WriteAscii ("<br>");
					start = i + 1;
				} else if (cell && c == '|' && !oddSlash) {
					Write (text, start, i);
					WriteAscii ("\\");
					start = i;
				} else if (c == MarkdownInlineRenderer.AtomicSpace) {
					text[i] = ' ';
				}

				oddSlash = c == '\\' && !oddSlash;
			}

			Write (text, start, end);
		}

		void RenderHeading (MarkdownNode node)
		{
			var text = GetInlines (node.First, null);

			Trim (text, out int start, out int end);

			if (start == end)
				return;

			BeginLine ();
			Repeat ('#', node.Name![1] - '0');
			WriteAscii (" ");
			WriteSingleLine (text, start, end, false);
			EndLine ();
		}

		Group OpenGroup (MarkdownNode node)
		{
			bool prefixed = node.Name is "blockquote" or "dd";

			if (prefixed)
				prefixes.Add (node.Name == "dd" ? new Prefix (":", 2) : new Prefix (null, 0));

			return new Group (node, lines, prefixed);
		}

		void RenderChildren (MarkdownNode parent)
		{
			var stack = new Stack<Group> ();

			stack.Push (OpenGroup (parent));

			while (stack.Count != 0) {
				var group = stack.Pop ();
				var node = group.Next;

				// Empty children must not change the spacing between visible siblings.
				if (lines == group.Before)
					gapDepth = group.GapDepth;

				if (node == null) {
					if (group.Prefixed)
						PopPrefix ();
					continue;
				}

				group.Before = lines;
				group.GapDepth = gapDepth;
				group.Next = node.Next;

				if (lines != group.Initial && !(group.IsItem && IsList (node.Name) && node.Name != "ol"))
					Separate ();

				if (!IsBlock (node.Name)) {
					while (group.Next != null && !IsBlock (group.Next.Name))
						group.Next = group.Next.Next;

					stack.Push (group);
					RenderParagraph (node, group.Next);
				} else {
					stack.Push (group);

					if (IsList (node.Name) || IsHeading (node.Name) || IsPreformatted (node.Name) || node.Name is "hr" or "table")
						RenderNode (node);
					else
						stack.Push (OpenGroup (node));
				}
			}
		}

		static MarkdownNode? AfterSubtree (MarkdownNode root, MarkdownNode node)
		{
			while (node != root && node.Next == null)
				node = node.Parent!;

			return node == root ? null : node.Next;
		}

		static bool IsRowGroup (string? name)
		{
			return name is "thead" or "tbody" or "tfoot";
		}

		static IEnumerable<MarkdownNode> Descendants (MarkdownNode root, bool tableStructureOnly = false)
		{
			var node = root.First;

			while (node != null) {
				yield return node;

				if (node.First != null && (!tableStructureOnly || IsRowGroup (node.Name) || node.Name == "colgroup"))
					node = node.First;
				else
					node = AfterSubtree (root, node);
			}
		}

		static string? GetLanguage (MarkdownNode node)
		{
			var attr = node.GetAttribute ("class");
			int i = 0;

			if (attr == null)
				return null;

			while (i < attr.Length) {
				while (i < attr.Length && IsSpace (attr[i]))
					i++;

				int start = i;
				while (i < attr.Length && !IsSpace (attr[i]))
					i++;

				if (i - start <= 9 || i - start > 73 || string.CompareOrdinal (attr, start, "language-", 0, 9) != 0)
					continue;

				int j = start + 9;
				while (j < i && attr[j] is (>= 'a' and <= 'z') or (>= 'A' and <= 'Z') or (>= '0' and <= '9') or '+' or '_' or '.' or '-')
					j++;

				if (j == i)
					return attr.Substring (start + 9, i - start - 9);
			}

			return null;
		}

		static IEnumerable<char> PreformattedText (MarkdownNode root)
		{
			bool initial = root.SkipInitialLF, cr = false;

			foreach (var node in Descendants (root)) {
				var text = node.Text;

				if (node.Name == "br") {
					cr = false;
					text = "\n";
				}

				if (text == null)
					continue;

				foreach (char c in text) {
					if (c == '\n' && cr) {
						cr = false;
						continue;
					}

					cr = c == '\r';

					if (initial) {
						initial = false;

						if (cr || c == '\n')
							continue;
					}

					yield return cr ? '\n' : c;
				}
			}
		}

		void RenderPreformatted (MarkdownNode root)
		{
			var language = GetLanguage (root);

			for (var node = root.First; language == null && node != null; node = node.Next) {
				if (node.Name == "code")
					language = GetLanguage (node);
			}

			// Size the fence without buffering a second copy of the preformatted text.
			int longest = 2, run = 0;
			char previous = '\0';
			long count = 0;

			foreach (char c in PreformattedText (root)) {
				if (!char.IsSurrogatePair (previous, c))
					count++;

				run = c == '`' ? run + 1 : 0;
				longest = Math.Max (longest, run);
				CheckAvailable (count + 2L * longest + 4);
				previous = c;
			}

			BeginLine ();
			Repeat ('`', longest + 1);

			if (language != null)
				WriteAscii (language);

			EndLine ();

			bool open = false;
			previous = '\0';

			foreach (char c in PreformattedText (root)) {
				if (!open)
					BeginLine (c == '\n');

				if (c == '\n') {
					EndLine ();
					open = false;
				} else {
					if (!char.IsSurrogatePair (previous, c)) {
						CheckAvailable (1);
						length++;
					}

					Append (c);
					open = true;
				}

				previous = c;
			}

			if (open)
				EndLine ();

			BeginLine ();
			Repeat ('`', longest + 1);
			EndLine ();
		}

		static bool TryGetNumber (MarkdownNode node, string name, out long number)
		{
			var value = node.GetAttribute (name);

			if (value == null) {
				number = 0;
				return false;
			}

			return long.TryParse (value, NumberStyles.Integer, CultureInfo.InvariantCulture, out number);
		}

		static string Decimal (long number)
		{
			return number.ToString (CultureInfo.InvariantCulture);
		}

		void RenderList (MarkdownNode node)
		{
			bool ordered = node.Name == "ol", first = true;
			bool reverse = ordered && node.HasAttribute ("reversed");
			bool adjacent = listEnd == lines && listLevel == prefixes.Count;
			char delimiter = adjacent && listMarker == '.' ? ')' : '.';
			char bullet = adjacent && listMarker == '-' ? '*' : '-';
			char last = '\0';
			long number = 1;

			if (ordered && TryGetNumber (node, "start", out long start)) {
				number = start;
			} else if (reverse) {
				number = 0;

				for (var item = node.First; item != null; item = item.Next) {
					if (item.Name == "li")
						number++;
				}
			}

			for (var item = node.First; item != null; item = item.Next) {
				if (item.Name != "li") {
					RenderNode (item);
					continue;
				}

				bool label = false;
				string marker;

				if (ordered) {
					if (TryGetNumber (item, "value", out long ordinal) && ordinal != number) {
						if (!first)
							delimiter = delimiter == '.' ? ')' : '.';

						number = ordinal;
					}

					label = reverse || number < 0 || number > 999999999;
					last = label ? bullet : delimiter;
					marker = label ? last + " " + Decimal (number) + "\\." : Decimal (number) + last;

					if (reverse && number > long.MinValue)
						number--;
					else if (!reverse && number < long.MaxValue)
						number++;
				} else {
					last = bullet;
					marker = bullet == '-' ? "-" : "*";
				}

				first = false;

				int before = lines;

				prefixes.Add (new Prefix (marker, label ? 2 : marker.Length + 1));

				if (label) {
					var head = item.First;

					while (head != null && IsWhitespace (head))
						head = head.Next;

					if (head != null && IsBlock (head.Name) && head.Name != "p") {
						WriteLine (string.Empty);
						Separate ();
					}
				}

				RenderChildren (item);

				if (lines == before)
					WriteLine (string.Empty);

				PopPrefix ();
			}

			if (last != '\0') {
				listEnd = lines;
				listLevel = prefixes.Count;
				listMarker = last;
			}
		}

		static bool IsCell (MarkdownNode node)
		{
			return node.Name is "th" or "td";
		}

		static bool HasSpan (MarkdownNode node, string name)
		{
			var span = node.GetAttribute (name);

			return span != null && span != "1";
		}

		static bool IsSimpleCell (MarkdownNode cell)
		{
			bool code = false, slash = false;
			MarkdownNode? afterCode = null;

			foreach (var node in Descendants (cell)) {
				if (IsBlock (node.Name))
					return false;

				if (node == afterCode)
					code = false;

				if (!code && node.Name is "code" or "kbd" or "tt" or "samp") {
					code = true;
					afterCode = AfterSubtree (cell, node);
					slash = false;
				} else if (code && node.Text != null) {
					foreach (char c in node.Text) {
						// Pipe-table parsers disagree on how many backslashes
						// to remove here; an entity is literal inside a code span.
						if (c == '|' && slash)
							return false;

						slash = c == '\\';
					}
				} else if (node.Name == "br") {
					slash = false;
				}
			}

			return true;
		}

		void WriteTableRow (MarkdownNode? row, int columns, bool separator = false)
		{
			var cell = row?.First;

			BeginLine ();
			WriteAscii ("|");

			for (int i = 0; i < columns; i++) {
				while (cell != null && !IsCell (cell))
					cell = cell.Next;

				WriteAscii (separator ? " ---" : " ");

				if (cell != null) {
					var text = GetInlines (cell.First, null);

					Trim (text, out int start, out int end);
					WriteSingleLine (text, start, end, true);
					cell = cell.Next;
				}

				WriteAscii (" |");
			}

			EndLine ();
		}

		static string DescribeSpan (MarkdownNode cell, string name)
		{
			if (HasSpan (cell, name) && TryGetNumber (cell, name, out long span))
				return " (" + name + " " + Decimal (span) + ")";

			return string.Empty;
		}

		void WriteFallbackRow (MarkdownNode row, int index)
		{
			WriteLine ("Row " + Decimal (index) + ":");

			int column = 0;

			for (var node = row.First; node != null; node = node.Next) {
				if (!IsCell (node)) {
					if (!IsWhitespace (node))
						RenderNode (node);
					continue;
				}

				prefixes.Add (new Prefix ("-", 2));

				var label = (node.Name == "th" ? "Header " : "Cell ") + Decimal (++column);

				WriteLine (label + DescribeSpan (node, "rowspan") + DescribeSpan (node, "colspan") + ":");

				if (node.First != null) {
					Separate ();
					RenderChildren (node);
				}

				PopPrefix ();
			}
		}

		static bool IsTableDecoration (MarkdownNode node)
		{
			return IsRowGroup (node.Name) || node.Name is "col" or "colgroup" || IsWhitespace (node);
		}

		void RenderTable (MarkdownNode root)
		{
			bool simple = true, caption = false;
			MarkdownNode? header = null;
			int columns = 0, rows = 0;

			foreach (var node in Descendants (root, true)) {
				if (node.Name == "caption") {
					int before = lines;

					if (caption)
						Separate ();

					RenderChildren (node);
					caption |= lines != before;
				} else if (node.Name == "tr") {
					int cells = 0, heads = 0;

					for (var cell = node.First; cell != null; cell = cell.Next) {
						if (IsWhitespace (cell))
							continue;

						cells++;

						if (cell.Name == "th")
							heads++;

						if (simple && (!IsCell (cell) || HasSpan (cell, "rowspan") || HasSpan (cell, "colspan") || !IsSimpleCell (cell)))
							simple = false;
					}

					if (cells == 0)
						simple = false;

					if (rows == 0 && heads > 0 && heads == cells)
						header = node;
					else if (heads != 0)
						simple = false;

					columns = Math.Max (columns, cells);
					rows++;
				} else if (!IsTableDecoration (node)) {
					simple = false;
				}
			}

			if (caption)
				Separate ();

			if (simple && rows > 0) {
				WriteTableRow (header, columns);
				WriteTableRow (null, columns, true);
			}

			int index = 0;

			foreach (var node in Descendants (root, true)) {
				if (node.Name == "tr") {
					if (!simple) {
						if (index != 0)
							Separate ();

						WriteFallbackRow (node, ++index);
					} else if (node != header) {
						WriteTableRow (node, columns);
					}
				} else if (!simple && node.Name != "caption" && !IsTableDecoration (node)) {
					RenderNode (node);
				}
			}
		}

		void RenderNode (MarkdownNode node)
		{
			if (IsList (node.Name) || node.Name == "table") {
				if (depth == MaxLayoutDepth)
					throw new FormatException ("The Markdown nested list/table layout limit has been exceeded.");

				depth++;

				if (node.Name == "table")
					RenderTable (node);
				else
					RenderList (node);

				depth--;
			} else if (IsHeading (node.Name)) {
				RenderHeading (node);
			} else if (IsPreformatted (node.Name)) {
				RenderPreformatted (node);
			} else if (node.Name == "hr") {
				WriteLine ("---");
			} else if (IsBlock (node.Name)) {
				RenderChildren (node);
			} else {
				RenderParagraph (node, node.Next);
			}
		}

		internal static void Render (HtmlToMarkdown options, MarkdownNode root, TextWriter writer)
		{
			var blocks = new MarkdownBlocks (options, writer);

			blocks.RenderChildren (root);
			blocks.Flush ();
		}
	}
}
