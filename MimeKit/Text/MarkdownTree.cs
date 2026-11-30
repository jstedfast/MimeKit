//
// MarkdownTree.cs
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
	sealed class MarkdownNode
	{
		readonly HtmlAttributeCollection? attributes;
		MarkdownNode? last;

		public readonly MarkdownNode? Parent;
		public readonly string? Name, Text;
		public MarkdownNode? First, Next;
		public bool SkipInitialLF;

		public MarkdownNode (MarkdownNode? parent, string? name, HtmlAttributeCollection? attributes = null, string? text = null)
		{
			this.attributes = attributes;
			Parent = parent;
			Name = name;
			Text = text;

			if (parent != null) {
				if (parent.last != null)
					parent.last.Next = this;
				else
					parent.First = this;

				parent.last = this;
			}
		}

		public bool HasAttribute (string name)
		{
			return attributes != null && attributes.Contains (name);
		}

		public string? GetAttribute (string name)
		{
			return attributes != null && attributes.TryGetValue (name, out var attr) ? attr.Value : null;
		}
	}

	sealed class MarkdownTree
	{
		sealed class Frame
		{
			public readonly string Name;
			public readonly HtmlTagToken Tag;
			public readonly int Serial;
			public LinkedListNode<Frame>? SameName, Style;
			public MarkdownNode? Block, Span;
			public long Generation;
			public bool Hidden;

			public Frame (string name, HtmlTagToken tag, int serial)
			{
				Name = name;
				Tag = tag;
				Serial = serial;
			}
		}

		static readonly string[] ParagraphScopes = ["template", "table", "td", "th", "caption", "button", "object"];
		static readonly string[] ListScopes = ["template", "ul", "ol", "dir", "menu"];
		static readonly string[] DefinitionScopes = ["template", "dl"];
		static readonly string[] RowScopes = ["template", "table"];
		static readonly string[] CellScopes = ["template", "table", "tr"];
		static readonly string[] TemplateScope = ["template"];
		static readonly string[] Headings = ["h1", "h2", "h3", "h4", "h5", "h6"];

		readonly Dictionary<string, LinkedListNode<Frame>> names = new (StringComparer.Ordinal);
		readonly LinkedList<Frame> open = new (), styles = new ();
		readonly Stack<Frame> reopen = new ();
		readonly MarkdownNode root = new (null, "body");
		readonly int maxDepth;
		MarkdownNode block;
		MarkdownNode? freshPre;
		int hidden, serial;
		long generation = 1, nodesRemaining;

		public MarkdownTree (int maxDepth, int inputLimit)
		{
			this.maxDepth = maxDepth;
			block = root;

			// Charge both original nodes and reopened spans, not just source characters.
			nodesRemaining = Math.Max (65536L, (long) inputLimit * 8) / 96;
		}

		MarkdownNode Append (MarkdownNode parent, string? name, HtmlTagToken? tag = null, string? text = null)
		{
			if (nodesRemaining-- == 0)
				throw new FormatException ("The Markdown working storage limit has been exceeded.");

			return new MarkdownNode (parent, name, tag?.Attributes, text);
		}

		// Lazy style reconstruction lets a paragraph own its text without enclosing blocks
		// in Markdown delimiters. A cached span is reusable until the enclosing block/styles change.
		MarkdownNode InlineParent (LinkedListNode<Frame>? style)
		{
			while (style != null && style.Value.Generation != generation) {
				reopen.Push (style.Value);
				style = style.Previous;
			}

			var parent = style?.Value.Span ?? block;

			while (reopen.Count > 0) {
				var frame = reopen.Pop ();

				parent = frame.Span = Append (parent, frame.Name, frame.Tag);
				frame.Generation = generation;
			}

			return parent;
		}

		void Remove (LinkedListNode<Frame> entry)
		{
			var frame = entry.Value;

			if (frame.SameName != null)
				names[frame.Name] = frame.SameName;
			else
				names.Remove (frame.Name);

			var style = frame.Style;
			if (style != null) {
				if (frame.Span == null && frame.Name is "a" or "abbr")
					InlineParent (style);

				if (style.Next != null)
					generation++;

				styles.Remove (style);
			}

			if (frame.Block != null) {
				block = frame.Block.Parent!;
				generation++;
			}

			if (frame.Hidden)
				hidden--;

			open.Remove (entry);
		}

		void Close (LinkedListNode<Frame> entry)
		{
			while (open.Last != entry)
				Remove (open.Last!);

			Remove (entry);
		}

		void CloseInScope (string name, string[] scopes)
		{
			if (!names.TryGetValue (name, out var entry))
				return;

			foreach (var scope in scopes) {
				if (names.TryGetValue (scope, out var boundary) && boundary.Value.Serial > entry.Value.Serial)
					return;
			}

			Close (entry);
		}

		bool ReconstructParagraph ()
		{
			if (hidden != 0 || !names.TryGetValue ("p", out var paragraph) || paragraph.Value.Block == null || open.Last == paragraph)
				return false;

			for (var node = open.Last!; node != paragraph; node = node.Previous!) {
				if (node.Value.Style == null || node.Value.Name is not ("a" or "b" or "strong" or "em" or "i" or "u" or "s" or "strike" or "code" or "tt"))
					return false;
			}

			Remove (paragraph);
			return true;
		}

		void StartTag (HtmlTagToken tag, string name, bool foreign)
		{
			bool isBlock = !foreign && MarkdownBlocks.IsBlock (name);

			if (isBlock)
				CloseInScope ("p", ParagraphScopes);

			if (!foreign) {
				switch (name) {
				case "li":
					CloseInScope ("li", ListScopes);
					break;
				case "dd": case "dt":
					CloseInScope ("dd", DefinitionScopes);
					CloseInScope ("dt", DefinitionScopes);
					break;
				case "tr":
					CloseInScope ("tr", RowScopes);
					break;
				case "td": case "th":
					CloseInScope ("td", CellScopes);
					CloseInScope ("th", CellScopes);
					break;
				case "h1": case "h2": case "h3": case "h4": case "h5": case "h6":
					foreach (var heading in Headings)
						CloseInScope (heading, TemplateScope);
					break;
				case "a":
					CloseInScope ("a", TemplateScope);
					break;
				}
			}

			bool hide = tag.Attributes.Contains ("hidden") || name is "script" or "style" or "title" or "iframe" or "noframes" or "template";
			MarkdownNode? node = null;

			if (hidden == 0 && !hide) {
				if (isBlock) {
					node = Append (block, name, tag);
				} else if (!foreign && name is "br" or "img") {
					Append (InlineParent (styles.Last), name, tag);
					return;
				}
			}

			if ((foreign ? tag.IsEmptyElement : HtmlTreeConstruction.IsVoidElement (tag.Id, name)) ||
				(tag.IsEmptyElement && tag.Id == HtmlTagId.Unknown && name != "template"))
				return;

			if (open.Count >= maxDepth)
				throw new FormatException ("The HTML element depth limit has been exceeded.");

			var frame = new Frame (name, tag, ++serial) { Hidden = hide, Block = node };
			names.TryGetValue (name, out frame.SameName);
			names[name] = open.AddLast (frame);

			if (hide)
				hidden++;

			if (node != null) {
				if (name is "pre" or "listing" or "textarea")
					freshPre = node;

				block = node;
				generation++;
			} else if (!foreign && hidden == 0 && name is "a" or "abbr" or "b" or "strong" or "em" or "i" or "u" or "s" or "strike" or "del" or "code" or "tt" or "kbd" or "samp" or "q") {
				frame.Style = styles.AddLast (frame);
			}
		}

		// HTML folds ASCII letters only: e.g. the Kelvin sign is not a 'k' in a tag name.
		static string NormalizeName (string name)
		{
			for (int i = 0; i < name.Length; i++) {
				if (name[i] is >= 'A' and <= 'Z') {
					var chars = name.ToCharArray ();

					for (; i < chars.Length; i++) {
						if (chars[i] is >= 'A' and <= 'Z')
							chars[i] = (char) (chars[i] + ('a' - 'A'));
					}

					return new string (chars);
				}
			}

			return name;
		}

		void ReadToken (HtmlTokenizer tokenizer, HtmlToken token)
		{
			bool foreign = tokenizer.HtmlNamespace != HtmlNamespace.Html;
			var tree = tokenizer.TreeConstruction;
			var disposition = tree.LastTag.Disposition;
			var tag = token as HtmlTagToken;
			var name = tag != null ? NormalizeName (tag.Name) : null;
			LinkedListNode<Frame>? ending = null;

			if (tag?.IsEndTag == true)
				names.TryGetValue (name!, out ending);

			if (freshPre != null) {
				freshPre.SkipInitialLF = token.Kind == HtmlTokenKind.Data;
				freshPre = null;
			}

			bool recovered = tag != null && !foreign && disposition == HtmlTreeConstruction.TagDisposition.Normal &&
				(name == "p" || (!tag.IsEndTag && name is "address" or "article" or "aside" or "blockquote" or "div" or
					"footer" or "header" or "main" or "nav" or "section" or "h1" or "h2" or "h3" or "h4" or "h5" or "h6")) &&
				ReconstructParagraph ();

			if (!recovered) {
				foreach (var closed in tree.ClosedElements) {
					var closedName = NormalizeName (closed.Name);

					for (int i = 0; i < closed.Count && names.TryGetValue (closedName, out var frame); i++) {
						if (frame.Value.Style != null && ending != null && (ending.Value.Style != null ||
							(ending.Value.Block != null && frame.Value.Serial < ending.Value.Serial)))
							break;

						Close (frame);
					}
				}
			}

			tree.ClearClosedElements ();

			if (tag != null) {
				if (disposition is HtmlTreeConstruction.TagDisposition.Ignored or HtmlTreeConstruction.TagDisposition.AttributesMerged)
					return;

				if (!tag.IsEndTag || name == "br") {
					StartTag (tag, name!, foreign);
				} else if (!recovered) {
					if (!names.TryGetValue (name!, out var frame) && name is "h1" or "h2" or "h3" or "h4" or "h5" or "h6") {
						foreach (var heading in Headings) {
							if (names.TryGetValue (heading, out var candidate) && (frame == null || candidate.Value.Serial > frame.Value.Serial))
								frame = candidate;
						}
					}

					if (frame?.Value.Style != null)
						Remove (frame);
					else if (frame != null)
						Close (frame);
				}
			} else if (hidden == 0 && !tree.IsInFrameset && token.Kind is HtmlTokenKind.Data or HtmlTokenKind.CData) {
				var text = ((HtmlDataToken) token).Data;

				if (text.IndexOf ('\0') >= 0)
					throw new FormatException ("The HTML text contains an embedded NUL.");

				Append (InlineParent (styles.Last), null, text: text);
			}
		}

		public MarkdownNode Read (TextReader reader)
		{
			var tokenizer = new HtmlTokenizer (reader) {
				MaxElementDepth = maxDepth,
				EnableFormattingRecovery = true,
				LimitExceededBehavior = HtmlLimitExceededBehavior.Throw,
				DecodeCharacterReferences = true,
				IgnoreTruncatedTags = true,
				ScriptingEnabled = false
			};

			tokenizer.TreeConstruction.TrackClosedElements = true;

			while (tokenizer.ReadNextToken (out var token))
				ReadToken (tokenizer, token);

			while (open.Last != null)
				Remove (open.Last);

			return root;
		}
	}
}
