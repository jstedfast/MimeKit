//
// HtmlToHtml.cs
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
	/// An HTML to HTML converter.
	/// </summary>
	/// <remarks>
	/// <para>Used to convert HTML into HTML.</para>
	/// <para>A tag that is truncated by the end of the input (e.g. <c>&lt;img src=x</c>) is dropped rather than
	/// being written to the output.</para>
	/// </remarks>
	/// <example>
	/// <code language="c#" source="Examples\MimeVisitorExamples.cs" region="HtmlPreviewVisitor" />
	/// </example>
	public class HtmlToHtml : TextConverter
	{
		HtmlNoScriptHandling noScriptHandling = HtmlNoScriptHandling.Unwrap;
		int maxElementDepth = HtmlTokenizer.DefaultMaxElementDepth;
		HtmlLimitExceededBehavior limitExceededBehavior;
		HtmlComplianceOptions complianceOptions = HtmlComplianceOptions.Default.Clone ();

		/// <summary>
		/// Initialize a new instance of the <see cref="HtmlToHtml"/> class.
		/// </summary>
		/// <remarks>
		/// Creates a new HTML to HTML converter.
		/// </remarks>
		public HtmlToHtml ()
		{
		}

		/// <summary>
		/// Get the input format.
		/// </summary>
		/// <remarks>
		/// Gets the input format.
		/// </remarks>
		/// <value>The input format.</value>
		public override TextFormat InputFormat {
			get { return TextFormat.Html; }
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
		/// Get or set whether the converter should remove HTML comments from the output.
		/// </summary>
		/// <remarks>
		/// Gets or sets whether the converter should remove HTML comments from the output.
		/// </remarks>
		/// <value><see langword="true" /> if the converter should remove comments; otherwise, <see langword="false" />.</value>
		public bool FilterComments {
			get; set;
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
		/// <example>
		/// <code language="c#" source="Examples\MimeVisitorExamples.cs" region="HtmlPreviewVisitor" />
		/// </example>
		/// <value>The html tag callback.</value>
		public HtmlTagCallback? HtmlTagCallback {
			get; set;
		}

		/// <summary>
		/// Get or set the maximum element depth.
		/// </summary>
		/// <remarks>
		/// <para>Gets or sets the maximum number of distinct nested elements that will be tracked while
		/// tokenizing the HTML (see <see cref="HtmlTokenizer.MaxElementDepth"/>).</para>
		/// <para>Consecutive nested elements that are identical share a single entry, so arbitrarily deep nesting
		/// of the same element does not count towards this limit. By default, if a start tag exceeds this limit, it is the
		/// last tag passed to the <see cref="HtmlTagCallback"/> and the remainder of the input is written to the
		/// output as encoded text.</para>
		/// </remarks>
		/// <value>The maximum element depth.</value>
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
		/// Get or set whether to track formatting that a browser may reconstruct.
		/// </summary>
		/// <remarks>
		/// <para>Enable this option when rewriting malformed HTML to recognize markup that a browser would
		/// see after implicitly closing and reopening a formatting element such as <c>&lt;i&gt;</c>.
		/// The converter tracks these elements to interpret the input; it does not invoke
		/// <see cref="HtmlTagCallback"/> for reconstructed start tags.</para>
		/// <para>With recovery disabled, malformed input that mixes formatting with SVG or MathML can
		/// cause a source tag to be read as text or part of a comment. In that case the callback does
		/// not see the tag, even if a browser recognizes it in the original input.</para>
		/// <para>Recovery uses bounded additional state and does not guarantee browser-equivalent parsing.
		/// If recovery cannot continue, the default behavior is to write the remaining visible input as
		/// literal text (so tags appear as text). Set <see cref="LimitExceededBehavior"/> to
		/// <see cref="HtmlLimitExceededBehavior.Throw"/> to stop conversion instead. <see cref="MaxElementDepth"/>
		/// applies whether or not formatting recovery is enabled.</para>
		/// </remarks>
		/// <value><see langword="true"/> to enable formatting recovery; otherwise, <see langword="false"/> (the default).</value>
		public bool EnableFormattingRecovery { get; set; }

		/// <summary>
		/// Get or set how the converter handles an exceeded structural limit.
		/// </summary>
		/// <remarks>
		/// The default is <see cref="HtmlLimitExceededBehavior.LiteralText"/>. In <see cref="HtmlLimitExceededBehavior.Throw"/>
		/// mode, conversion stops with a <see cref="FormatException"/>. Output already written to the destination is not rolled
		/// back.
		/// </remarks>
		/// <value>The behavior to use when the element depth or formatting recovery limit is exceeded.</value>
		/// <exception cref="ArgumentOutOfRangeException">
		/// <paramref name="value"/> is not a defined behavior.
		/// </exception>
		public HtmlLimitExceededBehavior LimitExceededBehavior {
			get { return limitExceededBehavior; }
			set {
				if (value != HtmlLimitExceededBehavior.LiteralText && value != HtmlLimitExceededBehavior.Throw)
					throw new ArgumentOutOfRangeException (nameof (value));

				limitExceededBehavior = value;
			}
		}

		/// <summary>
		/// Get or set the logger to use for reporting HTML compliance violations.
		/// </summary>
		/// <remarks>
		/// <para>Gets or sets the logger to use for reporting HTML compliance violations.</para>
		/// <para>Violations are reported as they are encountered during <see cref="Convert(TextReader, TextWriter)"/>
		/// (see <see cref="HtmlTokenizer.ComplianceLogger"/>). When the value is <see langword="null" /> (the default),
		/// no compliance checks are performed.</para>
		/// <para>Character references are checked even though the converter does not decode them.</para>
		/// </remarks>
		/// <value>The HTML compliance logger.</value>
		public IHtmlComplianceLogger? ComplianceLogger {
			get; set;
		}

		/// <summary>
		/// Get or set the options that control how HTML compliance violations are reported.
		/// </summary>
		/// <remarks>
		/// <para>Gets or sets the options that control how HTML compliance violations are reported.
		/// These options only have an effect when a <see cref="ComplianceLogger"/> has been set.</para>
		/// <para>Limits apply to each document separately: the count of reported issues restarts with
		/// every conversion.</para>
		/// </remarks>
		/// <value>The compliance options.</value>
		/// <exception cref="System.ArgumentNullException">
		/// <paramref name="value"/> is <see langword="null"/>.
		/// </exception>
		public HtmlComplianceOptions ComplianceOptions {
			get { return complianceOptions; }
			set {
				if (value is null)
					throw new ArgumentNullException (nameof (value));

				if (value == HtmlComplianceOptions.Default)
					complianceOptions = value.Clone ();
				else
					complianceOptions = value;
			}
		}

		/// <summary>
		/// Get or set how <c>&lt;noscript&gt;</c> elements should be handled.
		/// </summary>
		/// <remarks>
		/// <para>Gets or sets how <c>&lt;noscript&gt;</c> elements should be handled.</para>
		/// <para>The HTML5 specification tokenizes the content of a <c>&lt;noscript&gt;</c> element differently
		/// depending on whether scripting is enabled in the application that renders the HTML (see
		/// <see cref="HtmlTokenizer.ScriptingEnabled"/>). When scripting is enabled, the content is raw text;
		/// when scripting is disabled, the content is normal markup.</para>
		/// <note type="security">
		/// <para>If the <see cref="HtmlTagCallback"/> is being used to filter the HTML (for example, to remove
		/// remote images or event handler attributes), then the output is only filtered correctly if the
		/// <c>&lt;noscript&gt;</c> content is tokenized the same way that the application that eventually renders
		/// the output will interpret it. A mismatch in either direction allows content to bypass the callback:</para>
		/// <list type="bullet">
		/// <item><description>When using <see cref="HtmlNoScriptHandling.ScriptingEnabled"/>, if the output is
		/// rendered with scripting disabled (as is typical for email clients), markup inside <c>&lt;noscript&gt;</c>
		/// elements, such as tracking images, remote content and forms, is never seen by the callback but
		/// <em>is</em> rendered.</description></item>
		/// <item><description>When using <see cref="HtmlNoScriptHandling.ScriptingDisabled"/>, if the output is
		/// rendered with scripting enabled, a <c>&lt;/noscript&gt;</c> hidden inside a comment or a raw text element
		/// such as <c>&lt;style&gt;</c> within a <c>&lt;noscript&gt;</c> element will close the
		/// <c>&lt;noscript&gt;</c> element in the renderer, allowing markup that the callback never saw
		/// (including script event handlers) to be rendered. This is a cross-site scripting (XSS)
		/// vulnerability.</description></item>
		/// </list>
		/// <para>The default value is <see cref="HtmlNoScriptHandling.Unwrap"/>, which tokenizes the content of
		/// <c>&lt;noscript&gt;</c> elements as normal markup (so that it is passed to the <see cref="HtmlTagCallback"/>)
		/// and removes the <c>&lt;noscript&gt;</c> start and end tags from the output. Since the output then contains no
		/// <c>&lt;noscript&gt;</c> elements, it is interpreted the same way regardless of whether scripting is enabled
		/// in the renderer. The trade-off is that the fallback content of <c>&lt;noscript&gt;</c> elements is always
		/// displayed, even by renderers that have scripting enabled.</para>
		/// <para>Note that <see cref="HtmlToHtml"/> is not an HTML sanitizer. For displaying untrusted HTML,
		/// use a dedicated HTML sanitizer library.</para>
		/// </note>
		/// </remarks>
		/// <value>The method for handling <c>&lt;noscript&gt;</c> elements.</value>
		/// <exception cref="System.ArgumentOutOfRangeException">
		/// <paramref name="value"/> is not a valid <see cref="HtmlNoScriptHandling"/> value.
		/// </exception>
		public HtmlNoScriptHandling NoScriptHandling {
			get { return noScriptHandling; }
			set {
				if (value < HtmlNoScriptHandling.Unwrap || value > HtmlNoScriptHandling.ScriptingDisabled)
					throw new ArgumentOutOfRangeException (nameof (value));

				noScriptHandling = value;
			}
		}

		/// <summary>
		/// Get or set whether the converter should only output an HTML fragment.
		/// </summary>
		/// <remarks>
		/// <para>Gets or sets whether the converter should output an entire HTML document or just a fragment
		/// of the HTML body content.</para>
		/// <para>When <see langword="true" />, the <c>&lt;!DOCTYPE&gt;</c>, <c>&lt;html&gt;</c>, <c>&lt;head&gt;</c>
		/// (including its content) and <c>&lt;body&gt;</c> tags are removed without being passed to the
		/// <see cref="HtmlTagCallback"/>.</para>
		/// </remarks>
		/// <value><see langword="true" /> if the converter should only output an HTML fragment; otherwise, <see langword="false" />.</value>
		public bool OutputHtmlFragment {
			get; set;
		}

		class HtmlToHtmlTagContext : HtmlTagContext
		{
			readonly HtmlTagToken tag;

			public HtmlToHtmlTagContext (HtmlTagToken htmlTag) : base (htmlTag.Id)
			{
				tag = htmlTag;
			}

			public override string TagName {
				get { return tag.Name; }
			}

			public override HtmlAttributeCollection Attributes {
				get { return tag.Attributes; }
			}

			public override bool IsEmptyElementTag {
				get { return tag.IsEmptyElement || tag.Id.IsEmptyElement (); }
			}

			public override bool IsEndTag {
				get { return tag.IsEndTag; }
			}
		}

		static void DefaultHtmlTagCallback (HtmlTagContext tagContext, HtmlWriter htmlWriter)
		{
			tagContext.WriteTag (htmlWriter, true);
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

			if (!string.IsNullOrEmpty (Header)) {
				if (HeaderFormat == HeaderFooterFormat.Text) {
					var converter = new TextToHtml { OutputHtmlFragment = true };

					using (var sr = new StringReader (Header))
						converter.Convert (sr, writer);
				} else {
					writer.Write (Header);
				}
			}

			ConvertHtml (reader, writer);

			if (!string.IsNullOrEmpty (Footer)) {
				if (FooterFormat == HeaderFooterFormat.Text) {
					var converter = new TextToHtml { OutputHtmlFragment = true };

					using (var sr = new StringReader (Footer))
						converter.Convert (sr, writer);
				} else {
					writer.Write (Footer);
				}
			}
		}

		static bool IsDocumentStructureTag (HtmlTagId id)
		{
			return id == HtmlTagId.Html || id == HtmlTagId.Head || id == HtmlTagId.Body;
		}

		static bool IsTemplate (HtmlTagToken tag)
		{
			return tag.Id == HtmlTagId.Unknown && tag.Name.Equals ("template", StringComparison.OrdinalIgnoreCase);
		}

		static bool IsAnchor (HtmlOpenElementStack.ClosedElement element)
		{
			return !element.IsForeign && element.Id == HtmlTagId.A;
		}

		// Get whether a start tag remains within the <head> element according to the "in head" insertion mode rules.
		// Any other start tag implicitly closes the <head> element (browsers then insert it into the <body>).
		static bool IsAllowedInHead (HtmlTagToken tag)
		{
			switch (tag.Id) {
			case HtmlTagId.Html:
			case HtmlTagId.Head:
			case HtmlTagId.Base:
			case HtmlTagId.BaseFont:
			case HtmlTagId.BGSound:
			case HtmlTagId.Link:
			case HtmlTagId.Meta:
			case HtmlTagId.Title:
			case HtmlTagId.NoScript:
			case HtmlTagId.NoFrames:
			case HtmlTagId.Style:
			case HtmlTagId.Script:
				return true;
			default:
				return IsTemplate (tag);
			}
		}

		static bool IsWhiteSpace (ReadOnlySpan<char> text)
		{
			foreach (var c in text) {
				if (c != ' ' && c != '\t' && c != '\n' && c != '\f' && c != '\r')
					return false;
			}

			return true;
		}

		// Note: This is also used by RtfToHtml to convert the HTML encapsulated within RTF (which is just as untrusted
		// as any other HTML), so that both converters share the same filtering logic.
		internal void ConvertHtml (TextReader reader, TextWriter writer)
		{
			using (var htmlWriter = new HtmlWriter (writer, true)) {
				var unwrapNoScript = noScriptHandling == HtmlNoScriptHandling.Unwrap;
				var fragment = OutputHtmlFragment;
				var callback = HtmlTagCallback ?? DefaultHtmlTagCallback;
				var stack = new HtmlTagContextStack<HtmlToHtmlTagContext> ();
				var tokenizer = new HtmlTokenizer (reader) {
					DecodeCharacterReferences = false,
					ScriptingEnabled = noScriptHandling == HtmlNoScriptHandling.ScriptingEnabled,
					IgnoreTruncatedTags = true,
					MaxElementDepth = maxElementDepth,
					EnableFormattingRecovery = EnableFormattingRecovery,
					LimitExceededBehavior = limitExceededBehavior,
					StreamLiteralText = true,
					ComplianceLogger = ComplianceLogger,
					ComplianceOptions = complianceOptions,
					ReuseDataTokens = true
				};
				var treeConstruction = tokenizer.TreeConstruction;
				HtmlToHtmlTagContext? headCtx = null;
				bool rawText = false;
				int headTemplateDepth = 0;
				bool headDone = false;
				HtmlToHtmlTagContext? ctx;

				treeConstruction.TrackClosedElements = true;
				treeConstruction.UnwrapNoScript = unwrapNoScript;

				// Note: When outputting a fragment, the content of the <head> element is removed. Browsers implicitly close the
				// <head> element when they encounter a start tag or non-whitespace text that does not belong in the <head> (and
				// insert that content into the <body>), so do the same. Otherwise, content that browsers would render could get
				// removed and, worse, the output could get interpreted differently than the tokenizer interpreted the input
				// (e.g. if an SVG or MathML element within the <head> remains open after the </head> end tag).
				void EndHead ()
				{
					if (headCtx != null) {
						stack.Pop ("head");
						headCtx = null;
					}

					headDone = true;
				}

				void ProcessEndTag (HtmlTagToken tag, HtmlTreeConstruction.TagDisposition disposition)
				{
					// Note: The <noscript> start tags are never written when unwrapping, so don't write the end tags either, even
					// for a <noscript> element within SVG or MathML content that gets implicitly closed.
					if (unwrapNoScript && tag.Id == HtmlTagId.NoScript)
						return;

					// Ignoring an end tag or moving a formatting element leaves its callback context open.
					if (disposition is HtmlTreeConstruction.TagDisposition.Ignored or HtmlTreeConstruction.TagDisposition.FormattingMoved) {
						// Note: The end tag may have been ignored because the <noscript> element (which is in the "special" category)
						// was in the way (e.g. </span> in <span><noscript><svg></span>). Since the <noscript> tags are not written
						// when unwrapping, the end tag would no longer be ignored when the output is parsed (implicitly closing any
						// SVG or MathML elements), so drop it.
						if (disposition == HtmlTreeConstruction.TagDisposition.Ignored && unwrapNoScript && treeConstruction.IsNoScriptOpen)
							return;

						ctx = stack.Peek (tag.Name);
					} else {
						ctx = stack.Pop (tag.Name);
					}

					if (ctx != null) {
						if (!stack.SuppressContent) {
							if (ctx.InvokeCallbackForEndTag) {
								ctx = new HtmlToHtmlTagContext (tag) {
									InvokeCallbackForEndTag = ctx.InvokeCallbackForEndTag,
									SuppressInnerContent = ctx.SuppressInnerContent,
									DeleteEndTag = ctx.DeleteEndTag,
									DeleteTag = ctx.DeleteTag
								};
								callback (ctx, htmlWriter);
							} else if (!ctx.DeleteEndTag) {
								htmlWriter.WriteEndTag (tag.Name);
							}
						}
					} else if (!stack.SuppressContent && !(fragment && IsDocumentStructureTag (tag.Id))) {
						// Write implicit end tags even without a matching context, since otherwise the end tags
						// written for the foreign elements beneath them would be ignored.
						ctx = new HtmlToHtmlTagContext (tag);
						callback (ctx, htmlWriter);
					}
				}

				void WriteImplicitEndTags (HtmlOpenElementStack.ClosedElement element)
				{
					var endTag = new HtmlTagToken (element.Name, true);

					for (int n = 0; n < element.Count; n++)
						ProcessEndTag (endTag, HtmlTreeConstruction.TagDisposition.Normal);
				}

				bool IsRetainedBlock (HtmlOpenElementStack.ClosedElement element)
				{
					return element.IsSpecial && !(unwrapNoScript && element.Id == HtmlTagId.NoScript);
				}

				void CloseImplicitAnchors (int first)
				{
					var closed = treeConstruction.ClosedElements;
					int lastFormatting = closed.Count - 1;
					long blocks = 0;

					while (lastFormatting >= first && !IsAnchor (closed[lastFormatting]))
						lastFormatting--;

					for (int i = first; i <= lastFormatting; i++) {
						var element = closed[i];

						if (IsRetainedBlock (element))
							blocks += element.Count;

						if (!IsAnchor (element) || stack.Peek (element.Name)?.DeleteEndTag == true)
							continue;

						// Don't move every nested formatting element across the same blocks. Close shared blocks
						// once instead, so the number of synthesized tags stays linear in the input.
						if (blocks >= HtmlTreeConstruction.FormattingMoveLimit && (i < lastFormatting || element.Count > 1)) {
							for (int j = first; j < i; j++) {
								if (IsRetainedBlock (closed[j]))
									WriteImplicitEndTags (closed[j]);
							}

							first = i + 1;
							blocks = 0;
						}

						var endTag = new HtmlTagToken (element.Name, true);

						for (int n = 0; n < element.Count && stack.Peek (element.Name)?.DeleteEndTag != true; n++) {
							// Each full group consumes an end tag just to move the formatting element on reparse.
							// Only the final end tag closes it and pops the callback context.
							for (long moves = blocks / HtmlTreeConstruction.FormattingMoveLimit; moves > 0; moves--)
								ProcessEndTag (endTag, HtmlTreeConstruction.TagDisposition.FormattingMoved);

							ProcessEndTag (endTag, HtmlTreeConstruction.TagDisposition.Normal);
						}
					}
				}

				while (tokenizer.ReadNextToken (out var token)) {
					switch (token.Kind) {
					default:
						if (fragment && !headDone && !rawText && token.Kind == HtmlTokenKind.Data && headTemplateDepth == 0 && !IsWhiteSpace (((HtmlDataToken) token).DataSpan))
							EndHead ();

						if (!stack.SuppressContent)
							htmlWriter.WriteToken (token);
						break;
					case HtmlTokenKind.CData:
						// A renderer may be in HTML rather than foreign content here. Keep the payload text in either case.
						if (!stack.SuppressContent)
							htmlWriter.WriteText (((HtmlDataToken) token).DataSpan);
						break;
					case HtmlTokenKind.Comment:
						if (!FilterComments && !stack.SuppressContent) {
							var comment = (HtmlCommentToken) token;

							// After unwrapping noscript, use </[CDATA[ to keep the bogus comment
							// from starting a CDATA section that consumes subsequent markup.
							if (comment.IsBangComment && comment.Comment.StartsWith ("[CDATA[", StringComparison.Ordinal) && treeConstruction.IsInForeignContentOnReparse)
								comment.IsBangComment = false;

							htmlWriter.WriteToken (comment);
						}
						break;
					case HtmlTokenKind.DocType:
						if (!fragment && !stack.SuppressContent)
							htmlWriter.WriteToken (token);
						break;
					case HtmlTokenKind.Tag:
						var tag = (HtmlTagToken) token;

						// Note: Some tags (e.g. <body>, <img> or </div>) implicitly close the open SVG and MathML elements. Since
						// the tag itself might not get written (e.g. if it gets removed by the callback), write explicit end tags
						// for those elements. Otherwise, the output would remain in foreign content and browsers would interpret
						// the remainder of the output differently than the tokenizer interpreted the input.
						//
						// The HTML elements that were closed above the outermost foreign element also need explicit end tags
						// because an end tag for a foreign element is only honored when that element is the current node. This
						// also makes the conversion idempotent since converting the output again will not implicitly close any
						// foreign elements.
						var closed = treeConstruction.ClosedElements;
						int lastExplicit = closed.Count - 1;

						// An omitted </noscript> cannot close any of its children on reparse.
						// Write all their end tags, not just those needed to leave foreign content.
						if (!(unwrapNoScript && tag.IsEndTag && tag.Id == HtmlTagId.NoScript)) {
							while (lastExplicit >= 0 && !closed[lastExplicit].IsForeign)
								lastExplicit--;
						}

						for (int i = 0; i <= lastExplicit; i++)
							WriteImplicitEndTags (closed[i]);

						// A new paragraph can pop an HTML anchor that a browser will reconstruct before a
						// later <svg>. Without recovery, explicitly close the anchor while it is still in scope.
						if (!tag.IsEndTag && tag.Id == HtmlTagId.P && !tokenizer.EnableFormattingRecovery && !stack.SuppressContent)
							CloseImplicitAnchors (lastExplicit + 1);

						treeConstruction.ClearClosedElements ();

						// Note: Browsers ignore every tag in a frameset document other than the frameset, frame and noframes tags (and
						// the html tags, which have no effect at that point). Since the ignored tags did not switch the tokenizer state
						// (e.g. <style>, <textarea> or <svg>), drop them so that they cannot change how the output is interpreted when
						// it is not a frameset document (e.g. if the callback removed the <frameset> tag or the output is a fragment).
						if (treeConstruction.IsInFrameset && tag.Id != HtmlTagId.FrameSet && tag.Id != HtmlTagId.Frame && tag.Id != HtmlTagId.NoFrames)
							break;

						// Note: Browsers ignore a <frameset> start tag once the frameset-ok flag is "not ok" (e.g. after a <body> start tag
						// or any content), or after the outermost frameset closes. Drop it so that it cannot take effect when the output
						// gets interpreted without the tokens that caused it to be ignored (e.g. if the callback removed the first frameset).
						if (tag.Id == HtmlTagId.FrameSet && !tag.IsEndTag && (!treeConstruction.IsInFrameset ||
							treeConstruction.LastTag.Disposition == HtmlTreeConstruction.TagDisposition.Ignored))
							break;

						// Note: The content of <noscript> elements has been tokenized as markup (as if scripting is disabled), so
						// remove the <noscript> tags themselves so that renderers with scripting enabled interpret it the same way.
						if (unwrapNoScript && tag.Id == HtmlTagId.NoScript)
							break;

						if (!tag.IsEndTag) {
							if (fragment && !headDone) {
								if (headCtx == null) {
									// Note: Any start tag that does not belong in the <head> means that the <body> has started, after
									// which browsers ignore any <head> tags.
									if (!IsAllowedInHead (tag))
										headDone = true;
								} else if (IsTemplate (tag)) {
									headTemplateDepth++;
								} else if (headTemplateDepth == 0 && !IsAllowedInHead (tag)) {
									EndHead ();
								}
							}

							if (fragment && IsDocumentStructureTag (tag.Id)) {
								// Drop the tag (and the content of <head>) without consulting the callback.
								if (tag.Id == HtmlTagId.Head) {
									// Note: Browsers ignore the self-closing flag on <head> as well as any subsequent <head> tags.
									if (!headDone && headCtx == null) {
										headCtx = new HtmlToHtmlTagContext (tag) {
											SuppressInnerContent = true,
											DeleteEndTag = true,
											DeleteTag = true
										};

										stack.Push (headCtx);
									}
								} else if (!tag.IsEmptyElement) {
									ctx = new HtmlToHtmlTagContext (tag) {
										DeleteEndTag = true,
										DeleteTag = true
									};

									stack.Push (ctx);
								}
							} else if (!tag.IsEmptyElement || treeConstruction.StartTagOpenedHtmlElement || tokenizer.TokenizerState != HtmlTokenizerState.Data) {
								// HTML ignores the slash on non-void elements such as <object/>. Keep the callback
								// context so SuppressInnerContent applies even when the tokenizer stays in Data.
								ctx = new HtmlToHtmlTagContext (tag);

								if (!stack.SuppressContent)
									callback (ctx, htmlWriter);

								stack.Push (ctx);
							} else if (!stack.SuppressContent) {
								ctx = new HtmlToHtmlTagContext (tag);
								callback (ctx, htmlWriter);
							}

							rawText = tokenizer.TokenizerState != HtmlTokenizerState.Data;
						} else {
							rawText = false;

							// A remaining callback context can belong to implicitly closed formatting.
							// Writing its end tag here could pop the foreign elements on reparse.
							if (treeConstruction.CouldCloseReconstructedFormatting (tag.Id) && !stack.SuppressContent && stack.Peek (tag.Name) != null)
								break;

							if (fragment && headCtx != null) {
								if (headTemplateDepth > 0) {
									if (IsTemplate (tag))
										headTemplateDepth--;
									else if (tag.Id == HtmlTagId.Head)
										break;
								} else if (tag.Id == HtmlTagId.Head) {
									ProcessEndTag (tag, treeConstruction.LastTag.Disposition);
									headCtx = null;
									headDone = true;
									break;
								} else if (tag.Id == HtmlTagId.Body || tag.Id == HtmlTagId.Html || tag.Id == HtmlTagId.Br) {
									EndHead ();
								}
							}

							ProcessEndTag (tag, treeConstruction.LastTag.Disposition);
						}
						break;
					}
				}

				htmlWriter.Flush ();
			}
		}
	}
}
