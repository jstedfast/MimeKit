//
// HtmlTokenizer.cs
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
using System.Buffers;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Diagnostics.CodeAnalysis;

namespace MimeKit.Text {
	/// <summary>
	/// An HTML tokenizer.
	/// </summary>
	/// <remarks>
	/// Tokenizes HTML text, emitting an <see cref="HtmlToken"/> for each token it encounters.
	/// </remarks>
	/// <example>
	/// <code language="c#" source="Examples\TextConverterExamples.cs" region="HtmlTokenizer"/>
	/// </example>
	public class HtmlTokenizer
	{
		// Specification: https://dev.w3.org/html5/spec-LC/tokenization.html
		const string DocType = "doctype";
		const string CData = "[CDATA[";

		const int MinimumBufferSize = 1024;

		internal const int DefaultMaxElementDepth = 4096;

		readonly HtmlEntityDecoder entity = new HtmlEntityDecoder ();
		readonly CharBuffer data = new CharBuffer (2048);
		readonly CharBuffer name = new CharBuffer (32);
		readonly HtmlTreeConstruction treeConstruction = new HtmlTreeConstruction (DefaultMaxElementDepth);

		readonly TextReader? textReader;
		readonly Stream? stream;
		Encoding? encoding;
		Decoder? decoder;

		readonly byte[] input;
		int inputEnd;

		readonly char[] buffer;
		int bufferIndex, bufferEnd;
		long bufferOffset;

		HtmlComplianceOptions complianceOptions = HtmlComplianceOptions.Default.Clone ();
		HtmlCappedComplianceLogger? cappedLogger;
		IHtmlComplianceLogger? logger;
		HtmlLimitExceededBehavior limitExceededBehavior;
		bool nestedComment;
		HashSet<string>? attributeNames;
		long markOffset;
		int markLineNumber;
		int markLinePosition;

		readonly char[] cdata = new char[3];
		int cdataIndex;

		string activeTagName = string.Empty;
		HtmlDocTypeToken? doctype;
		HtmlAttribute? attribute;
		HtmlTagToken? tag;
		char quote;

		bool decodeCharacterReferences = true;
		int linePosition = 1;
		int lineNumber = 1;

		bool detectByteOrderMark;
		bool isEndTag;
		bool bang;
		bool literalRemainder;
		bool started;
		bool eof;

		/// <summary>
		/// Initialize a new instance of the <see cref="HtmlTokenizer"/> class.
		/// </summary>
		/// <remarks>
		/// <para>Creates a new <see cref="HtmlTokenizer"/>.</para>
		/// <para>This constructor will attempt to auto-detect the appropriate encoding to use by examining the first four bytes of the stream
		/// and, if a unicode byte-order-mark is detected, use the appropriate unicode encoding. If no byte order mark is detected, then it will
		/// default to UTF-8.</para>
		/// </remarks>
		/// <param name="stream">The input stream.</param>
		public HtmlTokenizer (Stream stream) : this (stream, Encoding.UTF8)
		{
		}

		/// <summary>
		/// Initialize a new instance of the <see cref="HtmlTokenizer"/> class.
		/// </summary>
		/// <remarks>
		/// <para>Creates a new <see cref="HtmlTokenizer"/>.</para>
		/// <para>This constructor will attempt to auto-detect the appropriate encoding to use by examining the first four bytes of the stream
		/// and, if a unicode byte-order-mark is detected, use the appropriate unicode encoding. If no byte order mark is detected, then it will
		/// default to the user-supplied encoding.</para>
		/// </remarks>
		/// <param name="stream">The input stream.</param>
		/// <param name="encoding">The charset encoding of the stream.</param>
		public HtmlTokenizer (Stream stream, Encoding encoding) : this (stream, encoding, true)
		{
		}

		/// <summary>
		/// Initialize a new instance of the <see cref="HtmlTokenizer"/> class.
		/// </summary>
		/// <remarks>
		/// <para>Creates a new <see cref="HtmlTokenizer"/>.</para>
		/// <para>This constructor allows you to change the encoding the first time you read from the <see cref="HtmlTokenizer"/>. The
		/// <paramref name="detectEncodingFromByteOrderMarks"/> parameter detects the encoding by looking at the first four bytes of the stream.
		/// It will automatically recognize UTF-8, little-endian UTF-16, big-endian UTF-16, little-endian UTF-32, and big-endian UTF-32 text if
		/// the stream starts with the appropriate byte order marks. Otherwise, the user-provided encoding is used.</para>
		/// </remarks>
		/// <param name="stream">The input stream.</param>
		/// <param name="encoding">The charset encoding of the stream.</param>
		/// <param name="detectEncodingFromByteOrderMarks"><see langword="true" /> if byte order marks should be detected and used to override the <paramref name="encoding"/>; otherwise, <see langword="false" />.</param>
		/// <param name="bufferSize">The minimum buffer size to use for reading.</param>
		public HtmlTokenizer (Stream stream, Encoding encoding, bool detectEncodingFromByteOrderMarks, int bufferSize = 4096)
		{
			if (stream == null)
				throw new ArgumentNullException (nameof (stream));

			if (encoding == null)
				throw new ArgumentNullException (nameof (encoding));

			input = new byte[Math.Max (MinimumBufferSize, bufferSize)];
			buffer = new char[input.Length];

			if (!detectEncodingFromByteOrderMarks)
				decoder = encoding.GetDecoder ();

			this.detectByteOrderMark = !detectEncodingFromByteOrderMarks;
			this.encoding = encoding;
			this.stream = stream;
		}

		/// <summary>
		/// Initialize a new instance of the <see cref="HtmlTokenizer"/> class.
		/// </summary>
		/// <remarks>
		/// Creates a new <see cref="HtmlTokenizer"/>.
		/// </remarks>
		/// <param name="reader">The <see cref="TextReader"/>.</param>
		public HtmlTokenizer (TextReader reader)
		{
			if (reader == null)
				throw new ArgumentNullException (nameof (reader));

			input = Array.Empty<byte> ();
			buffer = new char[2048];
			textReader = reader;
		}

		/// <summary>
		/// Get or set whether the tokenizer should decode character references.
		/// </summary>
		/// <remarks>
		/// <para>Gets or sets whether the tokenizer should decode character references.</para>
		/// <note type="warning">Character references in attribute values will still be decoded
		/// even if this value is set to <see langword="false" />.</note>
		/// </remarks>
		/// <value><see langword="true" /> if character references should be decoded; otherwise, <see langword="false" />.</value>
		public bool DecodeCharacterReferences {
			get { return decodeCharacterReferences; }
			set { decodeCharacterReferences = value; }
		}

		/// <summary>
		/// Get the current HTML namespace detected by the tokenizer.
		/// </summary>
		/// <remarks>
		/// Gets the current HTML namespace detected by the tokenizer.
		/// </remarks>
		/// <value>The html namespace.</value>
		public HtmlNamespace HtmlNamespace {
			get { return treeConstruction.HtmlNamespace; }
		}

		/// <summary>
		/// Get or set whether the tokenizer should ignore truncated tags.
		/// </summary>
		/// <remarks>
		/// <para>Gets or sets whether the tokenizer should ignore truncated tags.</para>
		/// <para>If <see langword="false" /> and the stream abruptly ends in the middle of an HTML tag, it will be
		/// treated as an <see cref="HtmlDataToken"/> instead.</para>
		/// </remarks>
		/// <value><see langword="true" /> if truncated tags should be ignored; otherwise, <see langword="false" />.</value>
		public bool IgnoreTruncatedTags {
			get; set;
		}

		/// <summary>
		/// Get or set the maximum element depth.
		/// </summary>
		/// <remarks>
		/// <para>Gets or sets the maximum number of distinct nested elements that will be tracked.</para>
		/// <para>In order to tokenize the content of elements such as <c>&lt;style&gt;</c>, <c>&lt;title&gt;</c> and
		/// <c>&lt;![CDATA[</c> the same way that a web browser would, the tokenizer keeps track of which elements
		/// are open (and, in particular, whether they are SVG or MathML elements). Consecutive nested elements
		/// that are identical share a single entry, so arbitrarily deep nesting of the same element does not count
		/// towards this limit.</para>
		/// <para>Once a start tag exceeds this limit, the tokenizer can no longer reliably determine how the
		/// remainder of the document would be tokenized by a web browser. To avoid misinterpreting markup that
		/// follows, the default behavior returns that start tag and treats the remainder as literal text.
		/// See <see cref="LimitExceededBehavior"/>.</para>
		/// </remarks>
		/// <value>The maximum element depth.</value>
		/// <exception cref="System.ArgumentOutOfRangeException">
		/// <paramref name="value"/> is less than <c>1</c>.
		/// </exception>
		public int MaxElementDepth {
			get { return treeConstruction.MaxDepth; }
			set {
				if (value < 1)
					throw new ArgumentOutOfRangeException (nameof (value));

				treeConstruction.MaxDepth = value;
			}
		}

		/// <summary>
		/// Get or set whether to track formatting that a browser may reconstruct.
		/// </summary>
		/// <remarks>
		/// <para>In malformed HTML, closing a paragraph can implicitly close an unclosed formatting element
		/// such as <c>&lt;i&gt;</c>. A browser may reopen that element when it encounters more text. Enable
		/// this option to follow that formatting context more closely when deciding whether subsequent input
		/// is text or markup. Reconstructed elements do not produce extra tokens.</para>
		/// <para>By default, the tokenizer does not remember formatting elements after they leave the
		/// stack of open elements. In malformed HTML that mixes formatting with SVG or MathML, this can
		/// cause it to read a source tag as text or part of a comment where a browser recognizes markup.</para>
		/// <para>Recovery uses bounded additional state and does not implement full browser tree construction.
		/// If the tokenizer cannot recover within its limits, <see cref="LimitExceededBehavior"/> determines
		/// whether it reads the remainder as literal text or throws. <see cref="MaxElementDepth"/> applies
		/// independently. Set this option before the first call to <see cref="ReadNextToken"/>.</para>
		/// </remarks>
		/// <value><see langword="true"/> to enable formatting recovery; otherwise, <see langword="false"/> (the default).</value>
		/// <exception cref="InvalidOperationException">
		/// The value was changed after tokenization began.
		/// </exception>
		public bool EnableFormattingRecovery {
			get { return treeConstruction.FormattingRecoveryEnabled; }
			set {
				if (started && value != EnableFormattingRecovery)
					throw new InvalidOperationException ("Formatting recovery cannot be changed after tokenization has begun.");

				treeConstruction.FormattingRecoveryEnabled = value;
			}
		}

		/// <summary>
		/// Get or set how the tokenizer handles an exceeded structural limit.
		/// </summary>
		/// <remarks>
		/// The default is <see cref="HtmlLimitExceededBehavior.LiteralText"/>.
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
		/// <para>Violations are the parse errors defined by the tokenization section of the HTML Living
		/// Standard, and are reported as they are encountered by <see cref="ReadNextToken"/>. When the value
		/// is <see langword="null" /> (the default), no compliance checks are performed.</para>
		/// <para>Errors in the input stream itself (such as literal control characters, noncharacters or
		/// lone surrogates) are not reported.</para>
		/// </remarks>
		/// <value>The HTML compliance logger.</value>
		public IHtmlComplianceLogger? ComplianceLogger {
			get { return logger; }
			set {
				cappedLogger = null;
				logger = value;
			}
		}

		/// <summary>
		/// Get or set the options that control how HTML compliance violations are reported.
		/// </summary>
		/// <remarks>
		/// <para>Gets or sets the options that control how HTML compliance violations are reported.
		/// These options only have an effect when a <see cref="ComplianceLogger"/> has been set.</para>
		/// <para>Setting either this property or <see cref="ComplianceLogger"/>, or changing
		/// <see cref="HtmlComplianceOptions.MaxIssuesPerViolation"/>, restarts the count of reported issues.</para>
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

				cappedLogger = null;
			}
		}

		// Note: The options are read here, rather than when they are set, so that changes made to them after
		// the logger was set take effect. This is only reached when an issue is reported, so it is not on the
		// hot path.
		void LogIssue (HtmlComplianceViolation violation, long offset, int issueLineNumber, int issueLinePosition)
		{
			var issue = new HtmlComplianceIssue (violation, offset, issueLineNumber, issueLinePosition);
			int limit = complianceOptions.MaxIssuesPerViolation;

			if (limit > 0) {
				if (cappedLogger is null || cappedLogger.Limit != limit)
					cappedLogger = new HtmlCappedComplianceLogger (logger!, limit);

				cappedLogger.Log (issue);
			} else {
				cappedLogger = null;
				logger!.Log (issue);
			}
		}

		// Reports a violation at the position of the next (not yet consumed) character, or at the end of the input.
		void LogIssueAtCurrentPosition (HtmlComplianceViolation violation)
		{
			LogIssue (violation, bufferOffset + bufferIndex, lineNumber, linePosition);
		}

		// Reports a violation at the position of the character that was just consumed by TryRead().
		void LogIssueAtPreviousCharacter (HtmlComplianceViolation violation, char c)
		{
			// Note: A consumed '\n' moves to the start of the next line, so its own position on the previous line is unknown.
			// None of the characters that violations are reported for are '\n', but fall back to the current position.
			if (c == '\n')
				LogIssueAtCurrentPosition (violation);
			else
				LogIssue (violation, bufferOffset + bufferIndex - 1, lineNumber, linePosition - 1);
		}

		// Remembers the position of the character that was just consumed by TryRead() so that a violation can be reported
		// there later (e.g. the start of a DOCTYPE keyword or an attribute name). Never called for a consumed '\n'.
		void MarkPreviousCharacter ()
		{
			markOffset = bufferOffset + bufferIndex - 1;
			markLineNumber = lineNumber;
			markLinePosition = linePosition - 1;
		}

		void LogIssueAtMark (HtmlComplianceViolation violation)
		{
			LogIssue (violation, markOffset, markLineNumber, markLinePosition);
		}

		// Reports a '\0' that was just consumed by TryRead().
		void LogNullCharacter ()
		{
			if (logger != null)
				LogIssue (HtmlComplianceViolation.UnexpectedNullCharacter, bufferOffset + bufferIndex - 1, lineNumber, linePosition - 1);
		}

		void LogEndOfFile (HtmlComplianceViolation violation)
		{
			if (logger != null)
				LogIssueAtCurrentPosition (violation);
		}

		void LogInvalidDocTypeKeyword (bool invalidKeyword)
		{
			if (invalidKeyword)
				LogIssueAtMark (HtmlComplianceViolation.InvalidCharacterSequenceAfterDocTypeName);
			else
				LogIssueAtCurrentPosition (HtmlComplianceViolation.EofInDocType);
		}

		// eof-in-tag parse error
		HtmlToken? EmitEofInTag ()
		{
			LogEndOfFile (HtmlComplianceViolation.EofInTag);

			return EmitDataToken (false, true);
		}

		/// <summary>
		/// Get the tree-construction controller that tracks the document structure.
		/// </summary>
		internal HtmlTreeConstruction TreeConstruction {
			get { return treeConstruction; }
		}

		internal bool StreamLiteralText { get; set; }

		/// <summary>
		/// Get or set whether the tokenizer should behave as if scripting is enabled.
		/// </summary>
		/// <remarks>
		/// <para>Gets or sets whether the tokenizer should behave as if scripting is enabled.</para>
		/// <para>The default is <see langword="false" />, matching typical email renderers.</para>
		/// <para>This corresponds to the scripting flag described in the HTML5 specification and controls
		/// how the content of <c>&lt;noscript&gt;</c> elements is tokenized. When scripting is enabled, the
		/// content of a <c>&lt;noscript&gt;</c> element is treated as raw text and emitted as an
		/// <see cref="HtmlDataToken"/>. When scripting is disabled, the content is tokenized as normal markup
		/// (i.e. as tags, comments and character data).</para>
		/// <note type="security">If the tokens are being used to filter HTML that will later be rendered by
		/// another application (such as a web browser), then this value should match whether scripting will
		/// be enabled in that application. Otherwise, the renderer may interpret the content of
		/// <c>&lt;noscript&gt;</c> elements differently than the tokenizer did, allowing markup to bypass the
		/// filter. See <see cref="HtmlToHtml.NoScriptHandling"/> for details.</note>
		/// </remarks>
		/// <value><see langword="true" /> if the tokenizer should behave as if scripting is enabled; otherwise, <see langword="false" />.</value>
		public bool ScriptingEnabled {
			get { return treeConstruction.ScriptingEnabled; }
			set { treeConstruction.ScriptingEnabled = value; }
		}

		/// <summary>
		/// Get the current line number.
		/// </summary>
		/// <remarks>
		/// <para>This property is most commonly used for error reporting, but can be called
		/// at any time. The starting value for this property is <c>1</c>.</para>
		/// <para>Combined with <see cref="LinePosition"/>, a value of <c>1,1</c> indicates
		/// the start of the document.</para>
		/// </remarks>
		/// <value>The current line number.</value>
		public int LineNumber {
			get { return lineNumber; }
		}

		/// <summary>
		/// Get the current line position.
		/// </summary>
		/// <remarks>
		/// <para>This property is most commonly used for error reporting, but can be called
		/// at any time. The starting value for this property is <c>1</c>.</para>
		/// <para>Combined with <see cref="LineNumber"/>, a value of <c>1,1</c> indicates
		/// the start of the document.</para>
		/// </remarks>
		/// <value>The column position of the current line.</value>
		public int LinePosition {
			get { return linePosition; }
		}

		/// <summary>
		/// Get the current state of the tokenizer.
		/// </summary>
		/// <remarks>
		/// Gets the current state of the tokenizer.
		/// </remarks>
		/// <value>The current state of the tokenizer.</value>
		public HtmlTokenizerState TokenizerState {
			get; private set;
		}

		/// <summary>
		/// Create a DOCTYPE token.
		/// </summary>
		/// <remarks>
		/// Creates a DOCTYPE token.
		/// </remarks>
		/// <returns>The DOCTYPE token.</returns>
		protected virtual HtmlDocTypeToken CreateDocType ()
		{
			return new HtmlDocTypeToken ();
		}

		HtmlDocTypeToken CreateDocTypeToken (string rawTagName)
		{
			var token = CreateDocType ();
			token.RawTagName = rawTagName;
			return token;
		}

		/// <summary>
		/// Create an HTML comment token.
		/// </summary>
		/// <remarks>
		/// Creates an HTML comment token.
		/// </remarks>
		/// <returns>The HTML comment token.</returns>
		/// <param name="comment">The comment.</param>
		/// <param name="bogus"><see langword="true" /> if the comment is bogus; otherwise, <see langword="false" />.</param>
		protected virtual HtmlCommentToken CreateCommentToken (string comment, bool bogus = false)
		{
			return new HtmlCommentToken (comment, bogus);
		}

		/// <summary>
		/// Create an HTML character data token.
		/// </summary>
		/// <remarks>
		/// Creates an HTML character data token.
		/// </remarks>
		/// <returns>The HTML character data token.</returns>
		/// <param name="data">The character data.</param>
		protected virtual HtmlDataToken CreateDataToken (string data)
		{
			return new HtmlDataToken (data);
		}

		/// <summary>
		/// Create an HTML character data token.
		/// </summary>
		/// <remarks>
		/// Creates an HTML character data token.
		/// </remarks>
		/// <returns>The HTML character data token.</returns>
		/// <param name="cdata">The character data.</param>
		protected virtual HtmlCDataToken CreateCDataToken (string cdata)
		{
			return new HtmlCDataToken (cdata);
		}

		/// <summary>
		/// Create an HTML script data token.
		/// </summary>
		/// <remarks>
		/// Creates an HTML script data token.
		/// </remarks>
		/// <returns>The HTML script data token.</returns>
		/// <param name="scriptData">The script data.</param>
		protected virtual HtmlScriptDataToken CreateScriptDataToken (string scriptData)
		{
			return new HtmlScriptDataToken (scriptData);
		}

		/// <summary>
		/// Create an HTML tag token.
		/// </summary>
		/// <remarks>
		/// Creates an HTML tag token.
		/// </remarks>
		/// <returns>The HTML tag token.</returns>
		/// <param name="tagName">The tag name.</param>
		/// <param name="isEndTag"><see langword="true" /> if the tag is an end tag; otherwise, <see langword="false" />.</param>
		protected virtual HtmlTagToken CreateTagToken (string tagName, bool isEndTag = false)
		{
			return new HtmlTagToken (tagName, isEndTag);
		}

		/// <summary>
		/// Create an attribute.
		/// </summary>
		/// <remarks>
		/// Creates an attribute.
		/// </remarks>
		/// <returns>The attribute.</returns>
		/// <param name="attributeName">The attribute name.</param>
		protected virtual HtmlAttribute CreateAttribute (string attributeName)
		{
			return new HtmlAttribute (attributeName);
		}

		[MethodImpl (MethodImplOptions.AggressiveInlining)]
		static bool IsAlphaNumeric (int c)
		{
			return ((uint) (c - 'A') <= 'Z' - 'A') || ((uint) (c - 'a') <= 'z' - 'a') || ((uint) (c - '0') <= '9' - '0');
		}

		[MethodImpl (MethodImplOptions.AggressiveInlining)]
		static bool IsAsciiLetter (int c)
		{
			return ((uint) (c - 'A') <= 'Z' - 'A') || ((uint) (c - 'a') <= 'z' - 'a');
		}

		[MethodImpl (MethodImplOptions.AggressiveInlining)]
		static char ToLower (int c)
		{
			// check if the char is within the uppercase range
			if ((uint) (c - 'A') <= 'Z' - 'A')
				return (char) (c + 0x20);

			return (char) c;
		}

		static int SkipByteOrderMark (byte[] input, ReadOnlySpan<byte> preamble)
		{
			for (int i = 0; i < preamble.Length; i++) {
				if (input[i] != preamble[i])
					return 0;
			}

			return preamble.Length;
		}

		int DetectByteOrderMark ()
		{
#if NET6_0_OR_GREATER
			var preamble = encoding!.Preamble;
#else
			var preamble = encoding!.GetPreamble ();
#endif

			if (preamble.Length == 0)
				return 0;

			do {
				int nread = stream!.Read (input, inputEnd, input.Length - inputEnd);

				if (nread == 0)
					break;

				inputEnd += nread;
			} while (inputEnd < preamble.Length);

			return SkipByteOrderMark (input, preamble);
		}

		[MemberNotNull (nameof (decoder))]
		int DetectEncodingFromByteOrderMarks ()
		{
			do {
				int nread = stream!.Read (input!, inputEnd, input!.Length - inputEnd);

				if (nread == 0)
					break;

				inputEnd += nread;
			} while (inputEnd < 4);

			int first2Bytes = inputEnd >= 2 ? input[0] << 8 | input[1] : 0;
			int next2Bytes = inputEnd >= 4 ? (input[2] << 8 |input[3]) : 0;
			const int UTF32BE = 12001;

			switch (first2Bytes) {
			case 0x0000:
				if (next2Bytes == 0xFEFF)
					encoding = Encoding.GetEncoding (UTF32BE);
				break;
			case 0xFEFF:
				encoding = Encoding.BigEndianUnicode;
				break;
			case 0xFFFE:
				if (next2Bytes == 0x0000)
					encoding = Encoding.UTF32;
				else
					encoding = Encoding.Unicode;
				break;
			case 0xEFBB:
				if ((next2Bytes & 0xFF00) == 0xBF00)
					encoding = new UTF8Encoding (true, true);
				break;
			}

			decoder = encoding!.GetDecoder ();

#if NET6_0_OR_GREATER
			var preamble = encoding.Preamble;
#else
			var preamble = encoding.GetPreamble ();
#endif

			return SkipByteOrderMark (input, preamble);
		}

		[MethodImpl (MethodImplOptions.AggressiveInlining)]
		void FillBuffer ()
		{
			if (bufferIndex == bufferEnd && !eof) {
				if (stream != null) {
					int inputIndex;

					if (decoder == null) {
						inputIndex = DetectEncodingFromByteOrderMarks ();
					} else {
						if (detectByteOrderMark) {
							inputIndex = DetectByteOrderMark ();
							detectByteOrderMark = false;
						} else {
							inputIndex = 0;
						}
					}

					bufferOffset += bufferEnd;
					bufferIndex = 0;
					bufferEnd = 0;

					do {
						if (inputIndex == inputEnd) {
							inputEnd = stream.Read (input, 0, input.Length);
							inputIndex = 0;
						}

						bufferEnd = decoder.GetChars (input, inputIndex, inputEnd - inputIndex, buffer, 0, inputEnd == 0);
						inputIndex = inputEnd;
					} while (bufferEnd == 0 && inputEnd > 0);

					inputEnd = 0;
				} else if (textReader != null) {
					bufferOffset += bufferEnd;
					bufferEnd = textReader.Read (buffer, 0, buffer.Length);
					bufferIndex = 0;
				} else {
					throw new InvalidOperationException ("No input stream or text reader has been provided.");
				}

				eof = bufferEnd == 0;
			}
		}

		[MethodImpl (MethodImplOptions.AggressiveInlining)]
		bool TryPeek (out char c)
		{
			FillBuffer ();

			if (bufferIndex < bufferEnd) {
				c = buffer[bufferIndex];
				return true;
			}

			c = '\0';

			return false;
		}

		[MethodImpl (MethodImplOptions.AggressiveInlining)]
		void IncrementLineNumber ()
		{
			linePosition = 1;
			lineNumber++;
		}

		[MethodImpl (MethodImplOptions.AggressiveInlining)]
		void ConsumeCharacter (char c)
		{
			if (c == '\n') {
				IncrementLineNumber ();
			} else {
				linePosition++;
			}

			bufferIndex++;
		}

		[MethodImpl (MethodImplOptions.AggressiveInlining)]
		bool TryRead (out char c)
		{
			FillBuffer ();

			if (bufferIndex < bufferEnd) {
				c = buffer[bufferIndex++];

				if (c == '\n') {
					IncrementLineNumber ();
				} else {
					linePosition++;
				}

				return true;
			}

			c = '\0';

			return false;
		}

		// Updates the line number and line position after consuming the specified run of characters from the buffer.
		void UpdateLinePosition (int startIndex, int count)
		{
			var span = new ReadOnlySpan<char> (buffer, startIndex, count);
			int lastNewLine = span.LastIndexOf ('\n');

			if (lastNewLine == -1) {
				linePosition += count;
				return;
			}

#if NET8_0_OR_GREATER
			lineNumber += span.Slice (0, lastNewLine + 1).Count ('\n');
#else
			for (int i = 0; i <= lastNewLine; i++) {
				if (span[i] == '\n')
					lineNumber++;
			}
#endif

			linePosition = count - lastNewLine;
		}

		// Reads characters into 'data' until one of the 'specials' is found, then consumes and returns that character
		// like TryRead() does.
#if NET8_0_OR_GREATER
		bool TryReadDataUntil (SearchValues<char> specials, out char c)
#else
		bool TryReadDataUntil (ReadOnlySpan<char> specials, out char c)
#endif
		{
			FillBuffer ();

			while (bufferIndex < bufferEnd) {
				int left = bufferEnd - bufferIndex;
				var span = new ReadOnlySpan<char> (buffer, bufferIndex, left);
				int count = span.IndexOfAny (specials);

				if (count == -1) {
					data.Append (buffer, bufferIndex, left);
					UpdateLinePosition (bufferIndex, left);
					bufferIndex += left;
					FillBuffer ();
					continue;
				}

				if (count > 0) {
					data.Append (buffer, bufferIndex, count);
					UpdateLinePosition (bufferIndex, count);
					bufferIndex += count;
				}

				c = buffer[bufferIndex++];

				if (c == '\n') {
					IncrementLineNumber ();
				} else {
					linePosition++;
				}

				return true;
			}

			c = '\0';

			return false;
		}

		// Reads characters into both 'data' and 'name' until one of the 'specials' is found, then consumes and returns that
		// character like TryRead() does.
#if NET8_0_OR_GREATER
		bool TryReadNameUntil (SearchValues<char> specials, out char c)
#else
		bool TryReadNameUntil (ReadOnlySpan<char> specials, out char c)
#endif
		{
			FillBuffer ();

			while (bufferIndex < bufferEnd) {
				int left = bufferEnd - bufferIndex;
				var span = new ReadOnlySpan<char> (buffer, bufferIndex, left);
				int count = span.IndexOfAny (specials);

				if (count == -1) {
					data.Append (buffer, bufferIndex, left);
					name.Append (buffer, bufferIndex, left);
					UpdateLinePosition (bufferIndex, left);
					bufferIndex += left;
					FillBuffer ();
					continue;
				}

				if (count > 0) {
					data.Append (buffer, bufferIndex, count);
					name.Append (buffer, bufferIndex, count);
					UpdateLinePosition (bufferIndex, count);
					bufferIndex += count;
				}

				c = buffer[bufferIndex++];

				if (c == '\n') {
					IncrementLineNumber ();
				} else {
					linePosition++;
				}

				return true;
			}

			c = '\0';

			return false;
		}

		bool NameIs (string value)
		{
			if (name.Length != value.Length)
				return false;

			for (int i = 0; i < name.Length; i++) {
				if (ToLower (name[i]) != value[i])
					return false;
			}

			return true;
		}

		bool IsDuplicateAttribute (string attributeName)
		{
			attributeNames ??= new HashSet<string> (AsciiCaseInsensitiveComparer.Instance);

			if (tag!.Attributes.Count == 0)
				attributeNames.Clear ();

			return !attributeNames.Add (attributeName);
		}

		void EmitTagAttribute ()
		{
			var attributeName = name.ToCachedString ();

			// duplicate-attribute parse error
			if (logger != null && IsDuplicateAttribute (attributeName))
				LogIssueAtMark (HtmlComplianceViolation.DuplicateAttribute);

			attribute = CreateAttribute (attributeName);
			tag!.AddAttribute (attribute);
			name.Length = 0;
		}

		// Attribute names are compared after ASCII lowercasing (non-ASCII characters are compared as-is).
		sealed class AsciiCaseInsensitiveComparer : IEqualityComparer<string>
		{
			public static readonly AsciiCaseInsensitiveComparer Instance = new AsciiCaseInsensitiveComparer ();

			public bool Equals (string? x, string? y)
			{
				if (x is null || y is null)
					return x is null && y is null;

				if (x.Length != y.Length)
					return false;

				for (int i = 0; i < x.Length; i++) {
					if (ToLower (x[i]) != ToLower (y[i]))
						return false;
				}

				return true;
			}

			public int GetHashCode (string obj)
			{
				int hash = 5381;

				for (int i = 0; i < obj.Length; i++)
					hash = ((hash << 5) + hash) ^ ToLower (obj[i]);

				return hash;
			}
		}

		HtmlToken EmitCommentToken (string comment, bool bogus = false)
		{
			var token = CreateCommentToken (comment, bogus);
			token.IsBangComment = bang;
			data.Length = 0;
			name.Length = 0;
			bang = false;
			return token;
		}

		HtmlToken EmitCommentToken (CharBuffer comment, bool bogus = false)
		{
			return EmitCommentToken (comment.ToString (), bogus);
		}

		HtmlToken? EmitDocType ()
		{
			var token = doctype;
			data.Length = 0;
			doctype = null;

			// Note: The After DOCTYPE name state accumulates up to 6 characters in the name buffer while looking for
			// the PUBLIC or SYSTEM keywords. If the DOCTYPE ends before then, those characters must not leak into the
			// name of the next tag or attribute.
			name.Length = 0;

			// Note: An abruptly terminated DOCTYPE identifier (e.g. <!DOCTYPE x PUBLIC "...>) leaves the quote set.
			quote = '\0';

			return token;
		}

		// Note: When enabled, character data tokens are reused rather than allocated for each run of character data. This
		// is only safe for consumers that are done with each data token before reading the next token (e.g. HtmlToHtml).
		internal bool ReuseDataTokens {
			get; set;
		}

		HtmlScriptDataToken? reusableScriptDataToken;
		HtmlCDataToken? reusableCDataToken;
		HtmlDataToken? reusableDataToken;

		HtmlToken? EmitDataToken (bool encodeEntities, bool truncated)
		{
			if (data.Length == 0)
				return null;

			if (truncated && IgnoreTruncatedTags) {
				data.Length = 0;
				return null;
			}

			HtmlDataToken token;

			if (ReuseDataTokens) {
				token = reusableDataToken ??= new HtmlDataToken (HtmlTokenKind.Data, true);
				token.SetData (data);
			} else {
				token = CreateDataToken (data.ToString ());
			}

			token.EncodeEntities = encodeEntities;
			data.Length = 0;

			return token;
		}

		HtmlToken? EmitCDataToken ()
		{
			if (data.Length == 0)
				return null;

			HtmlDataToken token;

			if (ReuseDataTokens) {
				token = reusableCDataToken ??= new HtmlCDataToken ();
				token.SetData (data);
			} else {
				token = CreateCDataToken (data.ToString ());
			}

			data.Length = 0;

			return token;
		}

		HtmlToken? EmitScriptDataToken ()
		{
			if (data.Length == 0)
				return null;

			HtmlDataToken token;

			if (ReuseDataTokens) {
				token = reusableScriptDataToken ??= new HtmlScriptDataToken ();
				token.SetData (data);
			} else {
				token = CreateScriptDataToken (data.ToString ());
			}

			data.Length = 0;

			return token;
		}

		void ValidateEndTag ()
		{
			// Note: EmitTagToken() is always called after the '>' has been consumed.
			if (tag!.Attributes.Count > 0)
				LogIssueAtPreviousCharacter (HtmlComplianceViolation.EndTagWithAttributes, '>');

			if (tag.IsEmptyElement)
				LogIssueAtPreviousCharacter (HtmlComplianceViolation.EndTagWithTrailingSolidus, '>');
		}

		void ProcessCharacters (ReadOnlySpan<char> characters)
		{
			treeConstruction.ProcessCharacters (characters);

			if (treeConstruction.DepthExceeded)
				OnLimitExceeded (HtmlComplianceViolation.ElementDepthLimitExceeded, false);
		}

		void OnLimitExceeded (HtmlComplianceViolation violation, bool afterTag)
		{
			TokenizerState = HtmlTokenizerState.PlainText;
			literalRemainder = true;

			if (logger != null) {
				if (afterTag)
					LogIssueAtPreviousCharacter (violation, '>');
				else
					LogIssueAtCurrentPosition (violation);
			}

			if (LimitExceededBehavior == HtmlLimitExceededBehavior.Throw) {
				TokenizerState = HtmlTokenizerState.EndOfFile;

				throw new FormatException (violation == HtmlComplianceViolation.ElementDepthLimitExceeded ?
					$"HTML element depth exceeded MaxElementDepth ({MaxElementDepth})." : "HTML formatting recovery budget exceeded.");
			}
		}

		HtmlToken EmitTagToken ()
		{
			var token = tag!;

			if (logger != null && token.IsEndTag)
				ValidateEndTag ();

			var result = treeConstruction.ProcessTag (token);
			TokenizerState = result.TokenizerState;
			if (TokenizerState == HtmlTokenizerState.RawText || TokenizerState == HtmlTokenizerState.RcData)
				activeTagName = token.Id.ToHtmlTagName ();

			if (logger != null) {
				if (result.BrokeOutOfForeignContent)
					LogIssueAtPreviousCharacter (HtmlComplianceViolation.ForeignContentBreakout, '>');

				if (!token.IsEndTag) {
					if (result.Disposition == HtmlTreeConstruction.TagDisposition.Ignored)
						LogIssueAtPreviousCharacter (HtmlComplianceViolation.IgnoredStartTag, '>');
					else if (result.Disposition == HtmlTreeConstruction.TagDisposition.AttributesMerged)
						LogIssueAtPreviousCharacter (HtmlComplianceViolation.AttributesMergedIntoExistingElement, '>');
				}
			}

			// Note: If the stack of open elements overflowed, the tokenizer can no longer tell how a browser would tokenize the rest
			// of the input (e.g. an untracked <svg> would change how <style> or <![CDATA[ are handled), so fail closed by treating
			// the remainder of the input as literal text.
			if (treeConstruction.DepthExceeded)
				OnLimitExceeded (HtmlComplianceViolation.ElementDepthLimitExceeded, true);
			else if (treeConstruction.FormattingRecoveryExceeded)
				OnLimitExceeded (HtmlComplianceViolation.FormattingRecoveryLimitExceeded, true);

			// A failed stack update cannot describe the closures caused by an end tag. Keep it literal
			// so that reparsing the output cannot close foreign elements that the converter left open.
			if (token.IsEndTag && treeConstruction.DepthExceeded) {
				if (data.Length == 0 || data[data.Length - 1] != '>')
					data.Append ('>');

				tag = null;

				return EmitDataToken (true, false)!;
			}

			data.Length = 0;
			tag = null;

			return token;
		}

		// 8.2.4.69 Tokenizing character references
		//
		// Note: When DecodeCharacterReferences is disabled, this state is only entered in order to report compliance
		// issues, in which case the raw text of the character reference is preserved rather than being decoded.
		HtmlToken? ReadCharacterReference (HtmlTokenizerState next)
		{
			bool decode = DecodeCharacterReferences;

			if (!TryPeek (out char c)) {
				TokenizerState = HtmlTokenizerState.EndOfFile;
				data.Append ('&');

				if (next == HtmlTokenizerState.Data && treeConstruction.TracksCharacterData)
					OnSingleCharacter ('&');

				return EmitDataToken (decode, false);
			}

			switch (c) {
			case '\t': case '\r': case '\n': case '\f': case ' ': case '<': case '&':
				// no character is consumed, emit '&'
				TokenizerState = next;
				data.Append ('&');

				if (next == HtmlTokenizerState.Data && treeConstruction.TracksCharacterData)
					ProcessCharacters ("&".AsSpan ());

				return null;
			}

			// Note: The '&' has already been consumed.
			if (logger != null)
				MarkPreviousCharacter ();

			entity.Push ('&');

			if (!decode)
				data.Append ('&');

			while (entity.Push (c)) {
				ConsumeCharacter (c);

				if (!decode)
					data.Append (c);

				if (c == ';')
					break;

				if (!TryPeek (out c)) {
					TokenizerState = HtmlTokenizerState.EndOfFile;

					if (logger != null)
						ValidateCharacterReference (false, '\0');

					if (decode || (next == HtmlTokenizerState.Data && treeConstruction.TracksCharacterData)) {
						var value = entity.GetValue ();

						if (next == HtmlTokenizerState.Data && treeConstruction.TracksCharacterData)
							ProcessCharacters (value.AsSpan ());

						if (decode)
							data.Append (value);
					}

					entity.Reset ();

					return EmitDataToken (decode, false);
				}
			}

			TokenizerState = next;

			int unknown = logger != null ? ValidateCharacterReference (false, c) : -1;

			if (decode || (next == HtmlTokenizerState.Data && treeConstruction.TracksCharacterData)) {
				var value = entity.GetValue ();

				if (next == HtmlTokenizerState.Data && treeConstruction.TracksCharacterData)
					ProcessCharacters (value.AsSpan ());

				if (decode)
					data.Append (value);
			}
			entity.Reset ();

			if (unknown != -1)
				ReadAmbiguousAmpersand (false, unknown);

			return null;
		}

		// Logs the parse errors for the character reference that was pushed into the entity decoder and returns the
		// number of characters in an unknown named character reference (or -1 if it is numeric or a known name).
		int ValidateCharacterReference (bool inAttribute, char next)
		{
			entity.GetComplianceViolations (inAttribute, next, out var first, out var second);

			if (first != HtmlComplianceViolation.None)
				LogIssueAtMark (first);

			if (second != HtmlComplianceViolation.None)
				LogIssueAtMark (second);

			return entity.GetUnknownNamedLength ();
		}

		// 13.2.5.74 Ambiguous ampersand state
		//
		// Note: This state only needs to be emulated in order to report unknown named character references because
		// the ASCII alphanumeric characters that it consumes would otherwise be consumed as character data anyway.
		void ReadAmbiguousAmpersand (bool inAttribute, int length)
		{
			char c;

			while (TryPeek (out c) && IsAlphaNumeric (c)) {
				ConsumeCharacter (c);

				if (inAttribute)
					name.Append (c);

				data.Append (c);
				length++;
			}

			if (length > 0 && TryPeek (out c) && c == ';')
				LogIssueAtMark (HtmlComplianceViolation.UnknownNamedCharacterReference);
		}

		HtmlToken? ReadGenericRawTextLessThan (HtmlTokenizerState rawText, HtmlTokenizerState rawTextEndTagOpen)
		{
			data.Append ('<');

			if (TryPeek (out char c) && c == '/') {
				TokenizerState = rawTextEndTagOpen;
				ConsumeCharacter (c);
				data.Append ('/');
				name.Length = 0;
			} else {
				TokenizerState = rawText;
			}

			return null;
		}

		HtmlToken? ReadGenericRawTextEndTagOpen (bool decoded, HtmlTokenizerState rawText, HtmlTokenizerState rawTextEndTagName)
		{
			if (!TryPeek (out char c)) {
				TokenizerState = HtmlTokenizerState.EndOfFile;
				return EmitDataToken (decoded, false);
			}

			if (IsAsciiLetter (c)) {
				TokenizerState = rawTextEndTagName;
				ConsumeCharacter (c);
				name.Append (c);
				data.Append (c);
			} else {
				TokenizerState = rawText;
			}

			return null;
		}

		HtmlToken? ReadGenericRawTextEndTagName (bool decoded, HtmlTokenizerState rawText)
		{
			var current = TokenizerState;

			do {
				if (!TryPeek (out char c)) {
					TokenizerState = HtmlTokenizerState.EndOfFile;
					name.Length = 0;

					return EmitDataToken (decoded, false);
				}

				switch (c) {
				case '\t': case '\r': case '\n': case '\f': case ' ':
					if (NameIs (activeTagName)) {
						TokenizerState = HtmlTokenizerState.BeforeAttributeName;
						break;
					}

					goto default;
				case '/':
					if (NameIs (activeTagName)) {
						TokenizerState = HtmlTokenizerState.SelfClosingStartTag;
						break;
					}
					goto default;
				case '>':
					if (NameIs (activeTagName)) {
						ConsumeCharacter (c);
						tag = CreateTagToken (name.ToCachedString (), true);
						name.Length = 0;
						return EmitTagToken ();
					}
					goto default;
				default:
					if (!IsAsciiLetter (c)) {
						// Note: The current input character is not consumed; it gets reconsumed in the RCDATA/RAWTEXT state
						// so that, for example, the second '<' in "</styl</style>" can still start the real end tag.
						TokenizerState = rawText;
						name.Length = 0;
						return null;
					}

					name.Append (c);
					break;
				}

				// Note: we save the data in case we hit a parse error and have to emit a data token
				ConsumeCharacter (c);
				data.Append (c);
			} while (TokenizerState == current);

			tag = CreateTagToken (name.ToCachedString (), true);
			name.Length = 0;

			return null;
		}

#if NET8_0_OR_GREATER
		static readonly SearchValues<char> DataSpecials = SearchValues.Create (new char[] { '&', '<' });
#else
		static readonly char[] DataSpecials = new char[] { '&', '<' };
#endif

		// Note: The data state emits '\0' as-is, so it only needs to stop at '\0' in order to report it.
#if NET8_0_OR_GREATER
		static readonly SearchValues<char> LoggedDataSpecials = SearchValues.Create (new char[] { '\0', '&', '<' });
#else
		static readonly char[] LoggedDataSpecials = new char[] { '\0', '&', '<' };
#endif


		// 8.2.4.1 Data state
		HtmlToken? ReadData ()
		{
			var specials = logger != null ? LoggedDataSpecials : DataSpecials;

			do {
				int startIndex = data.Length;
				bool foundSpecial;

				foundSpecial = TryReadDataUntil (specials, out char c);

				if (treeConstruction.TracksCharacterData)
					ProcessCharacters (data.AsSpan ().Slice (startIndex));

				if (!foundSpecial) {
					TokenizerState = HtmlTokenizerState.EndOfFile;
					break;
				}

				if (literalRemainder) {
					data.Append (c);
					return EmitDataToken (true, false);
				}

				switch (c) {
				case '&':
					// Note: Until the tree builder no longer needs to be told about character data, character references need to
					// be decoded (even if the decoded values don't get emitted) in order to tell whether they are whitespace.
					if (DecodeCharacterReferences || logger != null || treeConstruction.TracksCharacterData) {
						TokenizerState = HtmlTokenizerState.CharacterReferenceInData;
						return null;
					}

					goto default;
				case '<':
					// Note: If the next character cannot begin a tag, a comment or a markup declaration, then the tag open
					// state would just emit the '<' as character data and reconsume the next character in the data state,
					// so avoid emitting a separate data token for each '<' (e.g. "<<<<<<<<").
					if (TryPeek (out char next) && next != '!' && next != '/' && next != '?' && !IsAsciiLetter (next)) {
						if (logger != null)
							LogIssueAtCurrentPosition (HtmlComplianceViolation.InvalidFirstCharacterOfTagName);

						goto default;
					}

					TokenizerState = HtmlTokenizerState.TagOpen;
					break;
				case '\0':
					// unexpected-null-character parse error, but emit it anyway (only reached when logging)
					LogIssueAtPreviousCharacter (HtmlComplianceViolation.UnexpectedNullCharacter, c);
					goto default;
				default:
					// Note: The special characters are never whitespace.
					if (treeConstruction.TracksCharacterData)
						OnSingleCharacter (c);

					data.Append (c);
					break;
				}
			} while (TokenizerState == HtmlTokenizerState.Data);

			var token = EmitDataToken (DecodeCharacterReferences, false);

			if (token is HtmlDataToken dataToken)
				dataToken.IsDataState = true;

			return token;
		}

		void OnSingleCharacter (char c)
		{
			ProcessCharacters (stackalloc char[] { c });
		}

		// 8.2.4.2 Character reference in data state
		HtmlToken? ReadCharacterReferenceInData ()
		{
			return ReadCharacterReference (HtmlTokenizerState.Data);
		}

#if NET8_0_OR_GREATER
		static readonly SearchValues<char> RcDataSpecials = SearchValues.Create (new char[] { '\0', '&', '<' });
#else
		static readonly char[] RcDataSpecials = new char[] { '\0', '&', '<' };
#endif

		// 8.2.4.3 RCDATA state
		HtmlToken? ReadRcData ()
		{
			do {
				if (!TryReadDataUntil (RcDataSpecials, out char c)) {
					TokenizerState = HtmlTokenizerState.EndOfFile;
					break;
				}

				switch (c) {
				case '&':
					if (DecodeCharacterReferences || logger != null) {
						TokenizerState = HtmlTokenizerState.CharacterReferenceInRcData;
						return null;
					}

					goto default;
				case '<':
					TokenizerState = HtmlTokenizerState.RcDataLessThan;
					return EmitDataToken (DecodeCharacterReferences, false);
				case '\0':
					LogNullCharacter ();
					data.Append ('\uFFFD');
					break;
				default:
					data.Append (c);
					break;
				}
			} while (TokenizerState == HtmlTokenizerState.RcData);

			return EmitDataToken (DecodeCharacterReferences, false);
		}

		// 8.2.4.4 Character reference in RCDATA state
		HtmlToken? ReadCharacterReferenceInRcData ()
		{
			return ReadCharacterReference (HtmlTokenizerState.RcData);
		}

#if NET8_0_OR_GREATER
		static readonly SearchValues<char> RawTextSpecials = SearchValues.Create (new char[] { '\0', '<' });
#else
		static readonly char[] RawTextSpecials = new char[] { '\0', '<' };
#endif

		// 8.2.4.5 RAWTEXT state
		HtmlToken? ReadRawText ()
		{
			do {
				if (!TryReadDataUntil (RawTextSpecials, out char c)) {
					TokenizerState = HtmlTokenizerState.EndOfFile;
					break;
				}

				switch (c) {
				case '<':
					TokenizerState = HtmlTokenizerState.RawTextLessThan;
					return EmitDataToken (false, false);
				case '\0':
					LogNullCharacter ();
					data.Append ('\uFFFD');
					break;
				default:
					data.Append (c);
					break;
				}
			} while (TokenizerState == HtmlTokenizerState.RawText);

			return EmitDataToken (false, false);
		}

		// 8.2.4.6 Script data state
		HtmlToken? ReadScriptData ()
		{
			do {
				if (!TryReadDataUntil (RawTextSpecials, out char c)) {
					TokenizerState = HtmlTokenizerState.EndOfFile;
					break;
				}

				switch (c) {
				case '<':
					TokenizerState = HtmlTokenizerState.ScriptDataLessThan;
					break;
				case '\0':
					LogNullCharacter ();
					data.Append ('\uFFFD');
					break;
				default:
					data.Append (c);
					break;
				}
			} while (TokenizerState == HtmlTokenizerState.ScriptData);

			return EmitScriptDataToken ();
		}

#if NET8_0_OR_GREATER
		static readonly SearchValues<char> PlainTextSpecials = SearchValues.Create (new char[] { '\0' });
#else
		static readonly char[] PlainTextSpecials = new char[] { '\0' };
#endif

		// 8.2.4.7 PLAINTEXT state
		HtmlToken? ReadPlainText ()
		{
			// The converter can consume a run incrementally. Preserve token boundaries for public tokenizer callers.
			if (literalRemainder && StreamLiteralText) {
				while (data.Length < 4096 && TryRead (out char c)) {
					if (c == '\0') {
						LogNullCharacter ();
						c = '\uFFFD';
					}

					data.Append (c);
				}

				if (eof) {
					TokenizerState = HtmlTokenizerState.EndOfFile;
				} else if (char.IsHighSurrogate (data[data.Length - 1]) && TryPeek (out char low) && char.IsLowSurrogate (low)) {
					ConsumeCharacter (low);
					data.Append (low);
				}

				return EmitDataToken (true, false);
			}

			while (TryReadDataUntil (PlainTextSpecials, out _)) {
				LogNullCharacter ();
				data.Append ('\uFFFD');
			}

			TokenizerState = HtmlTokenizerState.EndOfFile;

			// Note: If the depth limit was exceeded, then the remaining input is not the content of a <plaintext> element and
			// so needs to be encoded when written as HTML.
			return EmitDataToken (literalRemainder, false);
		}

		// 8.2.4.8 Tag open state
		HtmlToken? ReadTagOpen ()
		{
			if (!TryPeek (out char c)) {
				// eof-before-tag-name parse error: emit '<' as character data
				if (logger != null)
					LogIssueAtCurrentPosition (HtmlComplianceViolation.EofBeforeTagName);

				TokenizerState = HtmlTokenizerState.EndOfFile;
				data.Append ('<');
				return EmitDataToken (true, false);
			}

			// Note: we save the data in case we hit a parse error and have to emit a data token
			data.Append ('<');

			switch (c) {
			case '!':
				TokenizerState = HtmlTokenizerState.MarkupDeclarationOpen;
				ConsumeCharacter (c);
				data.Append (c);
				break;
			case '?':
				if (logger != null)
					LogIssueAtCurrentPosition (HtmlComplianceViolation.UnexpectedQuestionMarkInsteadOfTagName);

				TokenizerState = HtmlTokenizerState.BogusComment;
				ConsumeCharacter (c);
				data.Length = 1;
				data[0] = c;
				break;
			case '/':
				TokenizerState = HtmlTokenizerState.EndTagOpen;
				ConsumeCharacter (c);
				data.Append (c);
				break;
			default:
				if (IsAsciiLetter (c)) {
					TokenizerState = HtmlTokenizerState.TagName;
					ConsumeCharacter (c);
					data.Append (c);
					isEndTag = false;
					name.Append (c);
				} else {
					// invalid-first-character-of-tag-name parse error: emit the '<' as character data and
					// reconsume the current input character in the data state (e.g. the second '<' in "<<img>"
					// must still be able to start a tag).
					if (logger != null)
						LogIssueAtCurrentPosition (HtmlComplianceViolation.InvalidFirstCharacterOfTagName);

					TokenizerState = HtmlTokenizerState.Data;
				}
				break;
			}

			return null;
		}

		// 8.2.4.9 End tag open state
		HtmlToken? ReadEndTagOpen ()
		{
			if (!TryRead (out char c)) {
				// eof-before-tag-name parse error: emit "</" as character data
				if (logger != null)
					LogIssueAtCurrentPosition (HtmlComplianceViolation.EofBeforeTagName);

				TokenizerState = HtmlTokenizerState.EndOfFile;
				return EmitDataToken (true, false);
			}

			// Note: we save the data in case we hit a parse error and have to emit a data token
			data.Append (c);

			switch (c) {
			case '>': // missing-end-tag-name parse error
				if (logger != null)
					LogIssueAtPreviousCharacter (HtmlComplianceViolation.MissingEndTagName, c);

				// Note: per the HTML5 spec, "</>" is simply dropped (nothing is emitted).
				TokenizerState = HtmlTokenizerState.Data;
				data.Length = 0;
				break;
			default:
				if (IsAsciiLetter (c)) {
					TokenizerState = HtmlTokenizerState.TagName;
					isEndTag = true;
					name.Append (c);
				} else {
					// invalid-first-character-of-tag-name parse error
					if (logger != null)
						LogIssueAtPreviousCharacter (HtmlComplianceViolation.InvalidFirstCharacterOfTagName, c);

					TokenizerState = HtmlTokenizerState.BogusComment;
					data.Length = 1;
					data[0] = c == '\0' ? '\uFFFD' : c;
				}
				break;
			}

			return null;
		}

		// 8.2.4.10 Tag name state
		HtmlToken? ReadTagName ()
		{
			do {
				if (!TryRead (out char c)) {
					TokenizerState = HtmlTokenizerState.EndOfFile;
					name.Length = 0;

					return EmitEofInTag ();
				}

				// Note: we save the data in case we hit a parse error and have to emit a data token
				data.Append (c);

				switch (c) {
				case '\t': case '\r': case '\n': case '\f': case ' ':
					TokenizerState = HtmlTokenizerState.BeforeAttributeName;
					break;
				case '/':
					TokenizerState = HtmlTokenizerState.SelfClosingStartTag;
					break;
				case '>':
					tag = CreateTagToken (name.ToCachedString (), isEndTag);
					name.Length = 0;

					return EmitTagToken ();
				case '\0':
					LogNullCharacter ();
					name.Append ('\uFFFD');
					break;
				default:
					name.Append (c);
					break;
				}
			} while (TokenizerState == HtmlTokenizerState.TagName);

			tag = CreateTagToken (name.ToCachedString (), isEndTag);
			name.Length = 0;

			return null;
		}

		// 8.2.4.11 RCDATA less-than sign state
		HtmlToken? ReadRcDataLessThan ()
		{
			return ReadGenericRawTextLessThan (HtmlTokenizerState.RcData, HtmlTokenizerState.RcDataEndTagOpen);
		}

		// 8.2.4.12 RCDATA end tag open state
		HtmlToken? ReadRcDataEndTagOpen ()
		{
			return ReadGenericRawTextEndTagOpen (DecodeCharacterReferences, HtmlTokenizerState.RcData, HtmlTokenizerState.RcDataEndTagName);
		}

		// 8.2.4.13 RCDATA end tag name state
		HtmlToken? ReadRcDataEndTagName ()
		{
			return ReadGenericRawTextEndTagName (DecodeCharacterReferences, HtmlTokenizerState.RcData);
		}

		// 8.2.4.14 RAWTEXT less-than sign state
		HtmlToken? ReadRawTextLessThan ()
		{
			return ReadGenericRawTextLessThan (HtmlTokenizerState.RawText, HtmlTokenizerState.RawTextEndTagOpen);
		}

		// 8.2.4.15 RAWTEXT end tag open state
		HtmlToken? ReadRawTextEndTagOpen ()
		{
			return ReadGenericRawTextEndTagOpen (false, HtmlTokenizerState.RawText, HtmlTokenizerState.RawTextEndTagName);
		}

		// 8.2.4.16 RAWTEXT end tag name state
		HtmlToken? ReadRawTextEndTagName ()
		{
			return ReadGenericRawTextEndTagName (false, HtmlTokenizerState.RawText);
		}

		// 8.2.4.17 Script data less-than sign state
		HtmlToken? ReadScriptDataLessThan ()
		{
			data.Append ('<');

			if (TryPeek (out char c) && c == '/') {
				TokenizerState = HtmlTokenizerState.ScriptDataEndTagOpen;
				ConsumeCharacter (c);
				data.Append ('/');
				name.Length = 0;
			} else if (c == '!') {
				TokenizerState = HtmlTokenizerState.ScriptDataEscapeStart;
				ConsumeCharacter (c);
				data.Append ('!');
			} else {
				TokenizerState = HtmlTokenizerState.ScriptData;
			}

			return null;
		}

		// 8.2.4.18 Script data end tag open state
		HtmlToken? ReadScriptDataEndTagOpen ()
		{
			if (!TryPeek (out char c)) {
				TokenizerState = HtmlTokenizerState.EndOfFile;
				return EmitScriptDataToken ();
			}

			if (c == 'S' || c == 's') {
				TokenizerState = HtmlTokenizerState.ScriptDataEndTagName;
				ConsumeCharacter (c);
				name.Append ('s');
				data.Append (c);
			} else {
				TokenizerState = HtmlTokenizerState.ScriptData;
			}

			return null;
		}

		// 8.2.4.19 Script data end tag name state
		HtmlToken? ReadScriptDataEndTagName ()
		{
			do {
				if (!TryPeek (out char c)) {
					TokenizerState = HtmlTokenizerState.EndOfFile;
					name.Length = 0;

					return EmitScriptDataToken ();
				}

				switch (c) {
				case '\t': case '\r': case '\n': case '\f': case ' ':
					if (NameIs ("script")) {
						TokenizerState = HtmlTokenizerState.BeforeAttributeName;
						break;
					}
					goto default;
				case '/':
					if (NameIs ("script")) {
						TokenizerState = HtmlTokenizerState.SelfClosingStartTag;
						break;
					}
					goto default;
				case '>':
					if (NameIs ("script")) {
						ConsumeCharacter (c);
						tag = CreateTagToken (name.ToCachedString (), true);
						name.Length = 0;
						return EmitTagToken ();
					}
					goto default;
				default:
					if (!IsAsciiLetter (c)) {
						// Note: The current input character is reconsumed in the script data state.
						TokenizerState = HtmlTokenizerState.ScriptData;
						name.Length = 0;
						return null;
					}

					name.Append (c);
					break;
				}

				// Note: we save the data in case we hit a parse error and have to emit a data token
				ConsumeCharacter (c);
				data.Append (c);
			} while (TokenizerState == HtmlTokenizerState.ScriptDataEndTagName);

			tag = CreateTagToken (name.ToCachedString (), true);
			name.Length = 0;

			return null;
		}

		// 8.2.4.20 Script data escape start state
		HtmlToken? ReadScriptDataEscapeStart ()
		{
			if (TryPeek (out char c) && c == '-') {
				TokenizerState = HtmlTokenizerState.ScriptDataEscapeStartDash;
				ConsumeCharacter (c);
				data.Append ('-');
			} else {
				TokenizerState = HtmlTokenizerState.ScriptData;
			}

			return null;
		}

		// 8.2.4.21 Script data escape start dash state
		HtmlToken? ReadScriptDataEscapeStartDash ()
		{
			if (TryPeek (out char c) && c == '-') {
				TokenizerState = HtmlTokenizerState.ScriptDataEscapedDashDash;
				ConsumeCharacter (c);
				data.Append ('-');
			} else {
				TokenizerState = HtmlTokenizerState.ScriptData;
			}

			return null;
		}

		// 8.2.4.22 Script data escaped state
		HtmlToken? ReadScriptDataEscaped ()
		{
			HtmlToken? token = null;

			do {
				if (!TryRead (out char c)) {
					LogEndOfFile (HtmlComplianceViolation.EofInScriptHtmlCommentLikeText);
					TokenizerState = HtmlTokenizerState.EndOfFile;
					return EmitScriptDataToken ();
				}

				switch (c) {
				case '-':
					TokenizerState = HtmlTokenizerState.ScriptDataEscapedDash;
					data.Append ('-');
					break;
				case '<':
					TokenizerState = HtmlTokenizerState.ScriptDataEscapedLessThan;
					token = EmitScriptDataToken ();
					data.Append ('<');
					break;
				default:
					if (c == '\0')
						LogNullCharacter ();
					data.Append (c == '\0' ? '\uFFFD' : c);
					break;
				}
			} while (TokenizerState == HtmlTokenizerState.ScriptDataEscaped);

			return token;
		}

		// 8.2.4.23 Script data escaped dash state
		HtmlToken? ReadScriptDataEscapedDash ()
		{
			if (!TryRead (out char c)) {
				LogEndOfFile (HtmlComplianceViolation.EofInScriptHtmlCommentLikeText);
				TokenizerState = HtmlTokenizerState.EndOfFile;
				return EmitScriptDataToken ();
			}

			HtmlToken? token = null;

			switch (c) {
			case '-':
				TokenizerState = HtmlTokenizerState.ScriptDataEscapedDashDash;
				data.Append ('-');
				break;
			case '<':
				TokenizerState = HtmlTokenizerState.ScriptDataEscapedLessThan;
				token = EmitScriptDataToken ();
				data.Append ('<');
				break;
			default:
				TokenizerState = HtmlTokenizerState.ScriptDataEscaped;
				if (c == '\0')
					LogNullCharacter ();
				data.Append (c == '\0' ? '\uFFFD' : c);
				break;
			}

			return token;
		}

		// 8.2.4.24 Script data escaped dash dash state
		HtmlToken? ReadScriptDataEscapedDashDash ()
		{
			HtmlToken? token = null;

			do {
				if (!TryRead (out char c)) {
					LogEndOfFile (HtmlComplianceViolation.EofInScriptHtmlCommentLikeText);
					TokenizerState = HtmlTokenizerState.EndOfFile;
					return EmitScriptDataToken ();
				}

				switch (c) {
				case '-':
					data.Append ('-');
					break;
				case '<':
					TokenizerState = HtmlTokenizerState.ScriptDataEscapedLessThan;
					token = EmitScriptDataToken ();
					data.Append ('<');
					break;
				case '>':
					TokenizerState = HtmlTokenizerState.ScriptData;
					data.Append ('>');
					break;
				default:
					TokenizerState = HtmlTokenizerState.ScriptDataEscaped;
					if (c == '\0')
						LogNullCharacter ();
					data.Append (c == '\0' ? '\uFFFD' : c);
					break;
				}
			} while (TokenizerState == HtmlTokenizerState.ScriptDataEscapedDashDash);

			return token;
		}

		// 8.2.4.25 Script data escaped less-than sign state
		HtmlToken? ReadScriptDataEscapedLessThan ()
		{
			if (!TryPeek (out char c)) {
				TokenizerState = HtmlTokenizerState.ScriptDataEscaped;
				return null;
			}

			if (c == '/') {
				TokenizerState = HtmlTokenizerState.ScriptDataEscapedEndTagOpen;
				ConsumeCharacter (c);
				data.Append (c);
				name.Length = 0;
			} else if (IsAsciiLetter (c)) {
				TokenizerState = HtmlTokenizerState.ScriptDataDoubleEscapeStart;
				ConsumeCharacter (c);
				data.Append (c);
				name.Length = 0;
				name.Append (c);
			} else {
				TokenizerState = HtmlTokenizerState.ScriptDataEscaped;
			}

			return null;
		}

		// 8.2.4.26 Script data escaped end tag open state
		HtmlToken? ReadScriptDataEscapedEndTagOpen ()
		{
			if (!TryPeek (out char c)) {
				LogEndOfFile (HtmlComplianceViolation.EofInScriptHtmlCommentLikeText);
				TokenizerState = HtmlTokenizerState.EndOfFile;
				return EmitScriptDataToken ();
			}

			if (IsAsciiLetter (c)) {
				TokenizerState = HtmlTokenizerState.ScriptDataEscapedEndTagName;
				ConsumeCharacter (c);
				data.Append (c);
				name.Length = 0;
				name.Append (c);
			} else {
				TokenizerState = HtmlTokenizerState.ScriptDataEscaped;
			}

			return null;
		}

		// 8.2.4.27 Script data escaped end tag name state
		HtmlToken? ReadScriptDataEscapedEndTagName ()
		{
			do {
				if (!TryPeek (out char c)) {
					LogEndOfFile (HtmlComplianceViolation.EofInScriptHtmlCommentLikeText);
					TokenizerState = HtmlTokenizerState.EndOfFile;
					name.Length = 0;

					return EmitScriptDataToken ();
				}

				switch (c) {
				case '\t': case '\r': case '\n': case '\f': case ' ':
					if (NameIs ("script")) {
						TokenizerState = HtmlTokenizerState.BeforeAttributeName;
						break;
					}

					goto default;
				case '/':
					if (NameIs ("script")) {
						TokenizerState = HtmlTokenizerState.SelfClosingStartTag;
						break;
					}
					goto default;
				case '>':
					if (NameIs ("script")) {
						ConsumeCharacter (c);
						tag = CreateTagToken (name.ToCachedString (), true);
						name.Length = 0;
						return EmitTagToken ();
					}
					goto default;
				default:
					if (!IsAsciiLetter (c)) {
						// Note: The current input character is reconsumed in the script data escaped state.
						TokenizerState = HtmlTokenizerState.ScriptDataEscaped;
						name.Length = 0;
						return null;
					}

					name.Append (c);
					break;
				}

				// Note: we save the data in case we hit a parse error and have to emit a data token
				ConsumeCharacter (c);
				data.Append (c);
			} while (TokenizerState == HtmlTokenizerState.ScriptDataEscapedEndTagName);

			tag = CreateTagToken (name.ToCachedString (), true);
			name.Length = 0;

			return null;
		}

		// 8.2.4.28 Script data double escape start state
		HtmlToken? ReadScriptDataDoubleEscapeStart ()
		{
			do {
				if (!TryPeek (out char c)) {
					LogEndOfFile (HtmlComplianceViolation.EofInScriptHtmlCommentLikeText);
					TokenizerState = HtmlTokenizerState.EndOfFile;
					name.Length = 0;

					return EmitScriptDataToken ();
				}

				switch (c) {
				case '\t': case '\r': case '\n': case '\f': case ' ': case '/': case '>':
					if (NameIs ("script"))
						TokenizerState = HtmlTokenizerState.ScriptDataDoubleEscaped;
					else
						TokenizerState = HtmlTokenizerState.ScriptDataEscaped;
					name.Length = 0;
					break;
				default:
					if (!IsAsciiLetter (c)) {
						// Note: The current input character is reconsumed in the script data escaped state.
						TokenizerState = HtmlTokenizerState.ScriptDataEscaped;
						name.Length = 0;
						return null;
					}

					name.Append (c);
					break;
				}

				ConsumeCharacter (c);
				data.Append (c);
			} while (TokenizerState == HtmlTokenizerState.ScriptDataDoubleEscapeStart);

			return null;
		}

		// 8.2.4.29 Script data double escaped state
		HtmlToken? ReadScriptDataDoubleEscaped ()
		{
			do {
				if (!TryRead (out char c)) {
					LogEndOfFile (HtmlComplianceViolation.EofInScriptHtmlCommentLikeText);
					TokenizerState = HtmlTokenizerState.EndOfFile;
					return EmitScriptDataToken ();
				}

				switch (c) {
				case '-':
					TokenizerState = HtmlTokenizerState.ScriptDataDoubleEscapedDash;
					data.Append ('-');
					break;
				case '<':
					TokenizerState = HtmlTokenizerState.ScriptDataDoubleEscapedLessThan;
					data.Append ('<');
					break;
				default:
					if (c == '\0')
						LogNullCharacter ();
					data.Append (c == '\0' ? '\uFFFD' : c);
					break;
				}
			} while (TokenizerState == HtmlTokenizerState.ScriptDataDoubleEscaped);

			return null;
		}

		// 8.2.4.30 Script data double escaped dash state
		HtmlToken? ReadScriptDataDoubleEscapedDash ()
		{
			if (!TryRead (out char c)) {
				LogEndOfFile (HtmlComplianceViolation.EofInScriptHtmlCommentLikeText);
				TokenizerState = HtmlTokenizerState.EndOfFile;
				return EmitScriptDataToken ();
			}

			switch (c) {
			case '-':
				TokenizerState = HtmlTokenizerState.ScriptDataDoubleEscapedDashDash;
				data.Append ('-');
				break;
			case '<':
				TokenizerState = HtmlTokenizerState.ScriptDataDoubleEscapedLessThan;
				data.Append ('<');
				break;
			default:
				TokenizerState = HtmlTokenizerState.ScriptDataDoubleEscaped;
				if (c == '\0')
					LogNullCharacter ();
				data.Append (c == '\0' ? '\uFFFD' : c);
				break;
			}

			return null;
		}

		// 8.2.4.31 Script data double escaped dash dash state
		HtmlToken? ReadScriptDataDoubleEscapedDashDash ()
		{
			do {
				if (!TryRead (out char c)) {
					LogEndOfFile (HtmlComplianceViolation.EofInScriptHtmlCommentLikeText);
					TokenizerState = HtmlTokenizerState.EndOfFile;
					return EmitScriptDataToken ();
				}

				switch (c) {
				case '-':
					data.Append ('-');
					break;
				case '<':
					TokenizerState = HtmlTokenizerState.ScriptDataDoubleEscapedLessThan;
					data.Append ('<');
					break;
				case '>':
					TokenizerState = HtmlTokenizerState.ScriptData;
					data.Append ('>');
					break;
				default:
					TokenizerState = HtmlTokenizerState.ScriptDataDoubleEscaped;
					if (c == '\0')
						LogNullCharacter ();
					data.Append (c == '\0' ? '\uFFFD' : c);
					break;
				}
			} while (TokenizerState == HtmlTokenizerState.ScriptDataDoubleEscapedDashDash);

			return null;
		}

		// 8.2.4.32 Script data double escaped less-than sign state
		HtmlToken? ReadScriptDataDoubleEscapedLessThan ()
		{
			if (TryPeek (out char c) && c == '/') {
				TokenizerState = HtmlTokenizerState.ScriptDataDoubleEscapeEnd;
				ConsumeCharacter (c);
				data.Append ('/');
				name.Length = 0;
			} else {
				TokenizerState = HtmlTokenizerState.ScriptDataDoubleEscaped;
			}

			return null;
		}

		// 8.2.4.33 Script data double escape end state
		HtmlToken? ReadScriptDataDoubleEscapeEnd ()
		{
			do {
				TryPeek (out char c);

				switch (c) {
				case '\t': case '\r': case '\n': case '\f': case ' ': case '/': case '>':
					if (NameIs ("script"))
						TokenizerState = HtmlTokenizerState.ScriptDataEscaped;
					else
						TokenizerState = HtmlTokenizerState.ScriptDataDoubleEscaped;
					ConsumeCharacter (c);
					data.Append (c);
					name.Length = 0;
					break;
				default:
					if (!IsAsciiLetter (c)) {
						// Note: EOF also hits this case.
						TokenizerState = HtmlTokenizerState.ScriptDataDoubleEscaped;
						name.Length = 0;
					} else {
						ConsumeCharacter (c);
						name.Append (c);
						data.Append (c);
					}
					break;
				}
			} while (TokenizerState == HtmlTokenizerState.ScriptDataDoubleEscapeEnd);

			return null;
		}

		// 8.2.4.34 Before attribute name state
		HtmlToken? ReadBeforeAttributeName ()
		{
			do {
				if (!TryRead (out char c)) {
					TokenizerState = HtmlTokenizerState.EndOfFile;
					tag = null;

					return EmitEofInTag ();
				}

				// Note: we save the data in case we hit a parse error and have to emit a data token
				data.Append (c);

				switch (c) {
				case '\t': case '\r': case '\n': case '\f': case ' ':
					break;
				case '/':
					TokenizerState = HtmlTokenizerState.SelfClosingStartTag;
					return null;
				case '>':
					return EmitTagToken ();
				case '=':
					if (logger != null)
						LogIssueAtPreviousCharacter (HtmlComplianceViolation.UnexpectedEqualsSignBeforeAttributeName, c);
					goto default;
				case '"': case '\'': case '<':
					if (logger != null)
						LogIssueAtPreviousCharacter (HtmlComplianceViolation.UnexpectedCharacterInAttributeName, c);
					goto default;
				case '\0':
					LogNullCharacter ();
					goto default;
				default:
					if (logger != null)
						MarkPreviousCharacter ();
					TokenizerState = HtmlTokenizerState.AttributeName;
					name.Append (c == '\0' ? '\uFFFD' : c);
					return null;
				}
			} while (true);
		}

		// 8.2.4.35 Attribute name state
		HtmlToken? ReadAttributeName ()
		{
			do {
				if (!TryRead (out char c)) {
					TokenizerState = HtmlTokenizerState.EndOfFile;
					name.Length = 0;
					tag = null;

					return EmitEofInTag ();
				}

				// Note: we save the data in case we hit a parse error and have to emit a data token
				data.Append (c);

				switch (c) {
				case '\t': case '\r': case '\n': case '\f': case ' ':
					TokenizerState = HtmlTokenizerState.AfterAttributeName;
					break;
				case '/':
					TokenizerState = HtmlTokenizerState.SelfClosingStartTag;
					break;
				case '=':
					TokenizerState = HtmlTokenizerState.BeforeAttributeValue;
					break;
				case '>':
					EmitTagAttribute ();

					return EmitTagToken ();
				case '"': case '\'': case '<':
					if (logger != null)
						LogIssueAtPreviousCharacter (HtmlComplianceViolation.UnexpectedCharacterInAttributeName, c);
					goto default;
				case '\0':
					LogNullCharacter ();
					goto default;
				default:
					name.Append (c == '\0' ? '\uFFFD' : c);
					break;
				}
			} while (TokenizerState == HtmlTokenizerState.AttributeName);

			EmitTagAttribute ();

			return null;
		}

		// 8.2.4.36 After attribute name state
		HtmlToken? ReadAfterAttributeName ()
		{
			do {
				if (!TryRead (out char c)) {
					TokenizerState = HtmlTokenizerState.EndOfFile;
					tag = null;

					return EmitEofInTag ();
				}

				// Note: we save the data in case we hit a parse error and have to emit a data token
				data.Append (c);

				switch (c) {
				case '\t': case '\r': case '\n': case '\f': case ' ':
					break;
				case '/':
					TokenizerState = HtmlTokenizerState.SelfClosingStartTag;
					return null;
				case '=':
					TokenizerState = HtmlTokenizerState.BeforeAttributeValue;
					return null;
				case '>':
					return EmitTagToken ();
				case '"': case '\'': case '<':
					if (logger != null)
						LogIssueAtPreviousCharacter (HtmlComplianceViolation.UnexpectedCharacterInAttributeName, c);
					goto default;
				case '\0':
					LogNullCharacter ();
					goto default;
				default:
					if (logger != null)
						MarkPreviousCharacter ();
					TokenizerState = HtmlTokenizerState.AttributeName;
					name.Append (c == '\0' ? '\uFFFD' : c);
					return null;
				}
			} while (true);
		}

		// 8.2.4.37 Before attribute value state
		HtmlToken? ReadBeforeAttributeValue ()
		{
			do {
				if (!TryRead (out char c)) {
					TokenizerState = HtmlTokenizerState.EndOfFile;
					tag = null;

					return EmitEofInTag ();
				}

				// Note: we save the data in case we hit a parse error and have to emit a data token
				data.Append (c);

				switch (c) {
				case '\t': case '\r': case '\n': case '\f': case ' ':
					break;
				case '"':
					TokenizerState = HtmlTokenizerState.AttributeValueDoubleQuoted;
					quote = c;
					return null;
				case '\'':
					TokenizerState = HtmlTokenizerState.AttributeValueSingleQuoted;
					quote = c;
					return null;
				case '&':
					// Note: This is the start of an unquoted attribute value. Make sure that a stale quote character
					// (e.g. from an abruptly terminated DOCTYPE identifier) does not cause the character reference
					// state to resume in the quoted attribute value state.
					TokenizerState = HtmlTokenizerState.CharacterReferenceInAttributeValue;
					quote = '\0';
					return null;
				case '>':
					if (logger != null)
						LogIssueAtPreviousCharacter (HtmlComplianceViolation.MissingAttributeValue, c);
					return EmitTagToken ();
				case '<': case '=': case '`':
					if (logger != null)
						LogIssueAtPreviousCharacter (HtmlComplianceViolation.UnexpectedCharacterInUnquotedAttributeValue, c);
					goto default;
				case '\0':
					LogNullCharacter ();
					goto default;
				default:
					TokenizerState = HtmlTokenizerState.AttributeValueUnquoted;
					quote = '\0';
					name.Append (c == '\0' ? '\uFFFD' : c);
					return null;
				}
			} while (true);
		}

#if NET8_0_OR_GREATER
		static readonly SearchValues<char> AttributeValueDoubleQuotedSpecials = SearchValues.Create (new char[] { '\0', '&', '"' });
#else
		static readonly char[] AttributeValueDoubleQuotedSpecials = new char[] { '\0', '&', '"' };
#endif

		// 8.2.4.38 Attribute value (double-quoted) state
		HtmlToken? ReadAttributeValueDoubleQuoted ()
		{
			do {
				if (!TryReadNameUntil (AttributeValueDoubleQuotedSpecials, out char c)) {
					TokenizerState = HtmlTokenizerState.EndOfFile;
					name.Length = 0;

					return EmitEofInTag ();
				}

				// Note: we save the data in case we hit a parse error and have to emit a data token
				data.Append (c);

				switch (c) {
				case '&':
					TokenizerState = HtmlTokenizerState.CharacterReferenceInAttributeValue;
					return null;
				case '"':
					TokenizerState = HtmlTokenizerState.AfterAttributeValueQuoted;
					quote = '\0';
					break;
				default: // '\0'
					LogNullCharacter ();
					name.Append ('\uFFFD');
					break;
				}
			} while (TokenizerState == HtmlTokenizerState.AttributeValueDoubleQuoted);

			attribute!.Value = name.ToCachedString ();
			name.Length = 0;

			return null;
		}

#if NET8_0_OR_GREATER
		static readonly SearchValues<char> AttributeValueSingleQuotedSpecials = SearchValues.Create (new char[] { '\0', '&', '\'' });
#else
		static readonly char[] AttributeValueSingleQuotedSpecials = new char[] { '\0', '&', '\'' };
#endif

		// 8.2.4.39 Attribute value (single-quoted) state
		HtmlToken? ReadAttributeValueSingleQuoted ()
		{
			do {
				if (!TryReadNameUntil (AttributeValueSingleQuotedSpecials, out char c)) {
					TokenizerState = HtmlTokenizerState.EndOfFile;
					name.Length = 0;

					return EmitEofInTag ();
				}

				// Note: we save the data in case we hit a parse error and have to emit a data token
				data.Append (c);

				switch (c) {
				case '&':
					TokenizerState = HtmlTokenizerState.CharacterReferenceInAttributeValue;
					return null;
				case '\'':
					TokenizerState = HtmlTokenizerState.AfterAttributeValueQuoted;
					quote = '\0';
					break;
				default: // '\0'
					LogNullCharacter ();
					name.Append ('\uFFFD');
					break;
				}
			} while (TokenizerState == HtmlTokenizerState.AttributeValueSingleQuoted);

			attribute!.Value = name.ToCachedString ();
			name.Length = 0;

			return null;
		}

		// 8.2.4.40 Attribute value (unquoted) state
		HtmlToken? ReadAttributeValueUnquoted ()
		{
			do {
				if (!TryRead (out char c)) {
					TokenizerState = HtmlTokenizerState.EndOfFile;
					name.Length = 0;

					return EmitEofInTag ();
				}

				// Note: we save the data in case we hit a parse error and have to emit a data token
				data.Append (c);

				switch (c) {
				case '\t': case '\r': case '\n': case '\f': case ' ':
					TokenizerState = HtmlTokenizerState.BeforeAttributeName;
					break;
				case '&':
					TokenizerState = HtmlTokenizerState.CharacterReferenceInAttributeValue;
					return null;
				case '>':
					attribute!.Value = name.ToCachedString ();
					name.Length = 0;

					return EmitTagToken ();
				case '"': case '\'': case '<': case '=': case '`':
					if (logger != null)
						LogIssueAtPreviousCharacter (HtmlComplianceViolation.UnexpectedCharacterInUnquotedAttributeValue, c);
					goto default;
				case '\0':
					LogNullCharacter ();
					goto default;
				default:
					name.Append (c == '\0' ? '\uFFFD' : c);
					break;
				}
			} while (TokenizerState == HtmlTokenizerState.AttributeValueUnquoted);

			attribute!.Value = name.ToCachedString ();
			name.Length = 0;

			return null;
		}

		// 8.2.4.41 Character reference in attribute value state
		HtmlToken? ReadCharacterReferenceInAttributeValue ()
		{
			char additionalAllowedCharacter = quote == '\0' ? '>' : quote;

			if (!TryPeek (out char c)) {
				TokenizerState = HtmlTokenizerState.EndOfFile;
				name.Length = 0;

				return EmitEofInTag ();
			}

			switch (c) {
			case '\t': case '\r': case '\n': case '\f': case ' ': case '<': case '&':
				// no character is consumed, emit '&'
				name.Append ('&');
				break;
			default:
				if (c == additionalAllowedCharacter) {
					// this is not a character reference, nothing is consumed
					name.Append ('&');
					break;
				}

				// Note: The '&' has already been consumed.
				if (logger != null)
					MarkPreviousCharacter ();

				entity.Push ('&');

				// Note: 'data' already contains the '&' and accumulates the raw text in case the tag is truncated.
				while (entity.Push (c)) {
					ConsumeCharacter (c);
					data.Append (c);

					if (c == ';')
						break;

					if (!TryPeek (out c)) {
						TokenizerState = HtmlTokenizerState.EndOfFile;
						if (logger != null)
							ValidateCharacterReference (true, '\0');
						entity.Reset ();

						return EmitEofInTag ();
					}
				}

				int unknown = logger != null ? ValidateCharacterReference (true, c) : -1;

				name.Append (entity.GetAttributeValue (c));
				entity.Reset ();

				if (unknown != -1)
					ReadAmbiguousAmpersand (true, unknown);
				break;
			}

			switch (quote) {
			case '"': TokenizerState = HtmlTokenizerState.AttributeValueDoubleQuoted; break;
			case '\'': TokenizerState = HtmlTokenizerState.AttributeValueSingleQuoted; break;
			default: TokenizerState = HtmlTokenizerState.AttributeValueUnquoted; break;
			}

			return null;
		}

		// 8.2.4.42 After attribute value (quoted) state
		HtmlToken? ReadAfterAttributeValueQuoted ()
		{
			HtmlToken? token = null;

			if (!TryPeek (out char c)) {
				TokenizerState = HtmlTokenizerState.EndOfFile;
				return EmitEofInTag ();
			}

			switch (c) {
			case '\t': case '\r': case '\n': case '\f': case ' ':
				TokenizerState = HtmlTokenizerState.BeforeAttributeName;
				ConsumeCharacter (c);
				data.Append (c);
				break;
			case '/':
				TokenizerState = HtmlTokenizerState.SelfClosingStartTag;
				ConsumeCharacter (c);
				data.Append (c);
				break;
			case '>':
				ConsumeCharacter (c);
				token = EmitTagToken ();
				break;
			default:
				if (logger != null)
					LogIssueAtCurrentPosition (HtmlComplianceViolation.MissingWhitespaceBetweenAttributes);
				TokenizerState = HtmlTokenizerState.BeforeAttributeName;
				break;
			}

			return token;
		}

		// 8.2.4.43 Self-closing start tag state
		HtmlToken? ReadSelfClosingStartTag ()
		{
			if (!TryPeek (out char c)) {
				TokenizerState = HtmlTokenizerState.EndOfFile;
				return EmitEofInTag ();
			}

			if (c == '>') {
				ConsumeCharacter (c);
				tag!.IsEmptyElement = true;

				return EmitTagToken ();
			}

			// unexpected-solidus-in-tag parse error: reconsume the current input character in the before attribute
			// name state (e.g. "<img/onerror=...>" has an "onerror" attribute, not a "nerror" attribute).
			if (logger != null)
				LogIssueAtPreviousCharacter (HtmlComplianceViolation.UnexpectedSolidusInTag, '/');

			TokenizerState = HtmlTokenizerState.BeforeAttributeName;

			return null;
		}

#if NET8_0_OR_GREATER
		static readonly SearchValues<char> BogusCommentSpecials = SearchValues.Create (new char[] { '\0', '>' });
#else
		static readonly char[] BogusCommentSpecials = new char[] { '\0', '>' };
#endif

		// 8.2.4.44 Bogus comment state
		HtmlToken ReadBogusComment ()
		{
			do {
				if (!TryReadDataUntil (BogusCommentSpecials, out char c)) {
					TokenizerState = HtmlTokenizerState.EndOfFile;
					break;
				}

				if (c == '>')
					break;

				if (c == '\0')
					LogNullCharacter ();
				data.Append (c == '\0' ? '\uFFFD' : c);
			} while (true);

			TokenizerState = HtmlTokenizerState.Data;

			return EmitCommentToken (data, true);
		}

		// 8.2.4.45 Markup declaration open state
		HtmlToken? ReadMarkupDeclarationOpen ()
		{
			long startOffset = bufferOffset + bufferIndex;
			int startLineNumber = lineNumber;
			int startLinePosition = linePosition;
			bool cdataInHtml = false;
			int count = 0;
			char c = '\0';

			while (count < 2) {
				if (!TryPeek (out c))
					break;

				if (c != '-')
					break;

				// Note: we save the data in case we hit a parse error and have to emit a data token
				ConsumeCharacter (c);
				data.Append (c);
				count++;
			}

			if (count == 2) {
				// "<!--"
				TokenizerState = HtmlTokenizerState.CommentStart;
				name.Length = 0;
				return null;
			}

			if (count == 0) {
				// Check for "<!DOCTYPE " or "<![CDATA["
				//
				// Note: Only the characters that match the keyword are consumed. If a character does not match, it is not
				// consumed so that it gets reconsumed in the bogus comment state. This is important because the mismatched
				// character might be the '>' that terminates the bogus comment (e.g. "<!DOC>").
				if (c == 'D' || c == 'd') {
					// Note: we save the data in case we hit a parse error and have to emit a data token
					ConsumeCharacter (c);
					data.Append (c);
					name.Append (c);
					count = 1;

					while (count < 7) {
						if (!TryPeek (out c))
							break;

						if (ToLower (c) != DocType[count])
							break;

						// Note: we save the data in case we hit a parse error and have to emit a data token
						ConsumeCharacter (c);
						data.Append (c);
						name.Append (c);
						count++;
					}

					if (count == 7) {
						doctype = CreateDocTypeToken (name.ToString ());
						TokenizerState = HtmlTokenizerState.DocType;
						name.Length = 0;
						return null;
					}

					name.Length = 0;
				} else if (c == '[') {
					// Note: we save the data in case we hit a parse error and have to emit a data token
					ConsumeCharacter (c);
					data.Append (c);
					count = 1;

					while (count < 7) {
						if (!TryPeek (out c))
							break;

						if (c != CData[count])
							break;

						// Note: we save the data in case we hit a parse error and have to emit a data token
						ConsumeCharacter (c);
						data.Append (c);
						count++;
					}

					// Note: CDATA sections are only allowed in SVG and MathML content. Elsewhere, "<![CDATA[" starts a bogus comment.
					if (count == 7 && treeConstruction.IsInForeignContent) {
						TokenizerState = HtmlTokenizerState.CDataSection;
						data.Length = 0;
						return null;
					}

					cdataInHtml = count == 7;
				}
			}

			if (logger != null)
				LogIssue (cdataInHtml ? HtmlComplianceViolation.CDataInHtmlContent : HtmlComplianceViolation.IncorrectlyOpenedComment, startOffset, startLineNumber, startLinePosition);

			TokenizerState = HtmlTokenizerState.BogusComment;

			// trim the leading "<!"
			for (int i = 0; i < data.Length - 2; i++)
				data[i] = data[i + 2];
			data.Length -= 2;
			bang = true;

			return null;
		}

		// 8.2.4.46 Comment start state
		HtmlToken? ReadCommentStart ()
		{
			if (!TryRead (out char c)) {
				LogEndOfFile (HtmlComplianceViolation.EofInComment);
				TokenizerState = HtmlTokenizerState.Data;

				return EmitCommentToken (string.Empty);
			}

			data.Append (c);

			switch (c) {
			case '-':
				TokenizerState = HtmlTokenizerState.CommentStartDash;
				break;
			case '>':
				if (logger != null)
					LogIssueAtPreviousCharacter (HtmlComplianceViolation.AbruptClosingOfEmptyComment, c);
				TokenizerState = HtmlTokenizerState.Data;
				return EmitCommentToken (string.Empty);
			default:
				TokenizerState = HtmlTokenizerState.Comment;
				if (c == '\0')
					LogNullCharacter ();
				name.Append (c == '\0' ? '\uFFFD' : c);
				break;
			}

			return null;
		}

		// 8.2.4.47 Comment start dash state
		HtmlToken? ReadCommentStartDash ()
		{
			if (!TryRead (out char c)) {
				LogEndOfFile (HtmlComplianceViolation.EofInComment);
				TokenizerState = HtmlTokenizerState.Data;
				return EmitCommentToken (name);
			}

			data.Append (c);

			switch (c) {
			case '-':
				TokenizerState = HtmlTokenizerState.CommentEnd;
				break;
			case '>':
				if (logger != null)
					LogIssueAtPreviousCharacter (HtmlComplianceViolation.AbruptClosingOfEmptyComment, c);
				TokenizerState = HtmlTokenizerState.Data;
				return EmitCommentToken (name);
			default:
				TokenizerState = HtmlTokenizerState.Comment;
				name.Append ('-');
				if (c == '\0')
					LogNullCharacter ();
				name.Append (c == '\0' ? '\uFFFD' : c);
				break;
			}

			return null;
		}

#if NET8_0_OR_GREATER
		static readonly SearchValues<char> CommentSpecials = SearchValues.Create (new char[] { '\0', '-' });
#else
		static readonly char[] CommentSpecials = new char[] { '\0', '-' };
#endif

		// 8.2.4.48 Comment state
		HtmlToken? ReadComment ()
		{
			do {
				if (!TryReadNameUntil (CommentSpecials, out char c)) {
					TokenizerState = HtmlTokenizerState.EndOfFile;
					LogEndOfFile (HtmlComplianceViolation.EofInComment);
					return EmitCommentToken (name);
				}

				// Note: we save the data in case we hit a parse error and have to emit a data token
				data.Append (c);

				switch (c) {
				case '-':
					TokenizerState = HtmlTokenizerState.CommentEndDash;
					return null;
				default:
					if (c == '\0')
						LogNullCharacter ();
					name.Append (c == '\0' ? '\uFFFD' : c);
					break;
				}
			} while (true);
		}

		// 8.2.4.49 Comment end dash state
		HtmlToken? ReadCommentEndDash ()
		{
			if (!TryRead (out char c)) {
				LogEndOfFile (HtmlComplianceViolation.EofInComment);
				TokenizerState = HtmlTokenizerState.Data;
				return EmitCommentToken (name);
			}

			data.Append (c);

			switch (c) {
			case '-':
				// Note: "<!--" within a comment is a nested-comment parse error unless it is immediately followed by '>'.
				if (logger != null && name.Length >= 2 && name[name.Length - 2] == '<' && name[name.Length - 1] == '!')
					nestedComment = true;
				TokenizerState = HtmlTokenizerState.CommentEnd;
				break;
			default:
				TokenizerState = HtmlTokenizerState.Comment;
				name.Append ('-');
				if (c == '\0')
					LogNullCharacter ();
				name.Append (c == '\0' ? '\uFFFD' : c);
				break;
			}

			return null;
		}

		// 8.2.4.50 Comment end state
		HtmlToken? ReadCommentEnd ()
		{
			bool nested = nestedComment;

			nestedComment = false;

			do {
				if (!TryRead (out char c)) {
					LogEndOfFile (HtmlComplianceViolation.EofInComment);
					TokenizerState = HtmlTokenizerState.EndOfFile;
					return EmitCommentToken (name);
				}

				// Note: we save the data in case we hit a parse error and have to emit a data token
				data.Append (c);

				if (nested) {
					if (c != '>')
						LogIssueAtPreviousCharacter (HtmlComplianceViolation.NestedComment, c);
					nested = false;
				}

				switch (c) {
				case '>':
					TokenizerState = HtmlTokenizerState.Data;
					return EmitCommentToken (name);
				case '!':
					TokenizerState = HtmlTokenizerState.CommentEndBang;
					return null;
				case '-':
					name.Append ('-');
					break;
				default:
					TokenizerState = HtmlTokenizerState.Comment;
					name.Append ("--");
					if (c == '\0')
						LogNullCharacter ();
					name.Append (c == '\0' ? '\uFFFD' : c);
					return null;
				}
			} while (true);
		}

		// 8.2.4.51 Comment end bang state
		HtmlToken? ReadCommentEndBang ()
		{
			if (!TryRead (out char c)) {
				LogEndOfFile (HtmlComplianceViolation.EofInComment);
				TokenizerState = HtmlTokenizerState.EndOfFile;
				return EmitCommentToken (name);
			}

			data.Append (c);

			switch (c) {
			case '-':
				TokenizerState = HtmlTokenizerState.CommentEndDash;
				name.Append ("--!");
				break;
			case '>':
				if (logger != null)
					LogIssueAtPreviousCharacter (HtmlComplianceViolation.IncorrectlyClosedComment, c);
				TokenizerState = HtmlTokenizerState.Data;
				return EmitCommentToken (name);
			default:
				TokenizerState = HtmlTokenizerState.Comment;
				name.Append ("--!");
				if (c == '\0')
					LogNullCharacter ();
				name.Append (c == '\0' ? '\uFFFD' : c);
				break;
			}

			return null;
		}

		// 8.2.4.52 DOCTYPE state
		HtmlToken? ReadDocType ()
		{
			if (!TryPeek (out char c)) {
				LogEndOfFile (HtmlComplianceViolation.EofInDocType);
				TokenizerState = HtmlTokenizerState.EndOfFile;
				doctype!.ForceQuirksMode = true;
				name.Length = 0;

				return EmitDocType ();
			}

			TokenizerState = HtmlTokenizerState.BeforeDocTypeName;

			switch (c) {
			case '\t': case '\r': case '\n': case '\f': case ' ':
				ConsumeCharacter (c);
				data.Append (c);
				break;
			case '>':
				break;
			default:
				if (logger != null)
					LogIssueAtCurrentPosition (HtmlComplianceViolation.MissingWhitespaceBeforeDocTypeName);
				break;
			}

			return null;
		}

		// 8.2.4.53 Before DOCTYPE name state
		HtmlToken? ReadBeforeDocTypeName ()
		{
			do {
				if (!TryRead (out char c)) {
					LogEndOfFile (HtmlComplianceViolation.EofInDocType);
					TokenizerState = HtmlTokenizerState.EndOfFile;
					doctype!.ForceQuirksMode = true;
					return EmitDocType ();
				}

				// Note: we save the data in case we hit a parse error and have to emit a data token
				data.Append (c);

				switch (c) {
				case '\t': case '\r': case '\n': case '\f': case ' ':
					break;
				case '>':
					if (logger != null)
						LogIssueAtPreviousCharacter (HtmlComplianceViolation.MissingDocTypeName, c);
					TokenizerState = HtmlTokenizerState.Data;
					doctype!.ForceQuirksMode = true;
					return EmitDocType ();
				default:
					TokenizerState = HtmlTokenizerState.DocTypeName;
					if (c == '\0')
						LogNullCharacter ();
					name.Append (c == '\0' ? '\uFFFD' : c);
					return null;
				}
			} while (true);
		}

		// 8.2.4.54 DOCTYPE name state
		HtmlToken? ReadDocTypeName ()
		{
			do {
				if (!TryRead (out char c)) {
					LogEndOfFile (HtmlComplianceViolation.EofInDocType);
					TokenizerState = HtmlTokenizerState.EndOfFile;
					doctype!.Name = name.ToString ();
					doctype.ForceQuirksMode = true;
					name.Length = 0;

					return EmitDocType ();
				}

				// Note: we save the data in case we hit a parse error and have to emit a data token
				data.Append (c);

				switch (c) {
				case '\t': case '\r': case '\n': case '\f': case ' ':
					TokenizerState = HtmlTokenizerState.AfterDocTypeName;
					break;
				case '>':
					TokenizerState = HtmlTokenizerState.Data;
					doctype!.Name = name.ToString ();
					name.Length = 0;

					return EmitDocType ();
				case '\0':
					LogNullCharacter ();
					name.Append ('\uFFFD');
					break;
				default:
					name.Append (c);
					break;
				}
			} while (TokenizerState == HtmlTokenizerState.DocTypeName);

			doctype!.Name = name.ToString ();
			name.Length = 0;

			return null;
		}

		// 8.2.4.55 After DOCTYPE name state
		HtmlToken? ReadAfterDocTypeName ()
		{
			do {
				if (!TryRead (out char c)) {
					if (logger != null)
						LogInvalidDocTypeKeyword (name.Length > 0);
					TokenizerState = HtmlTokenizerState.EndOfFile;
					doctype!.ForceQuirksMode = true;
					return EmitDocType ();
				}

				// Note: we save the data in case we hit a parse error and have to emit a data token
				data.Append (c);

				switch (c) {
				case '\t': case '\r': case '\n': case '\f': case ' ':
					if (name.Length > 0) {
						// parse error: not "PUBLIC" or "SYSTEM"
						if (logger != null)
							LogInvalidDocTypeKeyword (true);
						TokenizerState = HtmlTokenizerState.BogusDocType;
						doctype!.ForceQuirksMode = true;
						name.Length = 0;
						return null;
					}
					break;
				case '>':
					if (name.Length > 0) {
						// parse error: not "PUBLIC" or "SYSTEM"
						if (logger != null)
							LogInvalidDocTypeKeyword (true);
						doctype!.ForceQuirksMode = true;
						name.Length = 0;
					}

					TokenizerState = HtmlTokenizerState.Data;
					return EmitDocType ();
				default:
					if (name.Length == 0 && logger != null)
						MarkPreviousCharacter ();

					name.Append (c);
					if (name.Length < 6)
						break;

					if (NameIs ("public")) {
						TokenizerState = HtmlTokenizerState.AfterDocTypePublicKeyword;
						doctype!.PublicKeyword = name.ToString ();
					} else if (NameIs ("system")) {
						TokenizerState = HtmlTokenizerState.AfterDocTypeSystemKeyword;
						doctype!.SystemKeyword = name.ToString ();
					} else {
						if (logger != null)
							LogInvalidDocTypeKeyword (true);
						TokenizerState = HtmlTokenizerState.BogusDocType;
						doctype!.ForceQuirksMode = true;
					}

					name.Length = 0;
					return null;
				}
			} while (true);
		}

		// 8.2.4.56 After DOCTYPE public keyword state
		HtmlToken? ReadAfterDocTypePublicKeyword ()
		{
			if (!TryRead (out char c)) {
				LogEndOfFile (HtmlComplianceViolation.EofInDocType);
				TokenizerState = HtmlTokenizerState.EndOfFile;
				doctype!.ForceQuirksMode = true;
				return EmitDocType ();
			}

			// Note: we save the data in case we hit a parse error and have to emit a data token
			data.Append (c);

			switch (c) {
			case '\t': case '\r': case '\n': case '\f': case ' ':
				TokenizerState = HtmlTokenizerState.BeforeDocTypePublicIdentifier;
				break;
			case '"': case '\'':
			if (logger != null)
				LogIssueAtPreviousCharacter (HtmlComplianceViolation.MissingWhitespaceAfterDocTypePublicKeyword, c);
				TokenizerState = HtmlTokenizerState.DocTypePublicIdentifierQuoted;
				doctype!.PublicIdentifier = string.Empty;
				doctype.PublicIdentifierQuote = c;
				quote = c;
				break;
			case '>':
			if (logger != null)
				LogIssueAtPreviousCharacter (HtmlComplianceViolation.MissingDocTypePublicIdentifier, c);
				TokenizerState = HtmlTokenizerState.Data;
				doctype!.ForceQuirksMode = true;
				return EmitDocType ();
			default:
			if (logger != null)
				LogIssueAtPreviousCharacter (HtmlComplianceViolation.MissingQuoteBeforeDocTypePublicIdentifier, c);
				TokenizerState = HtmlTokenizerState.BogusDocType;
				doctype!.ForceQuirksMode = true;
				break;
			}

			return null;
		}

		// 8.2.4.57 Before DOCTYPE public identifier state
		HtmlToken? ReadBeforeDocTypePublicIdentifier ()
		{
			do {
				if (!TryRead (out char c)) {
					LogEndOfFile (HtmlComplianceViolation.EofInDocType);
					TokenizerState = HtmlTokenizerState.EndOfFile;
					doctype!.ForceQuirksMode = true;
					return EmitDocType ();
				}

				// Note: we save the data in case we hit a parse error and have to emit a data token
				data.Append (c);

				switch (c) {
				case '\t': case '\r': case '\n': case '\f': case ' ':
					break;
				case '"': case '\'':
					TokenizerState = HtmlTokenizerState.DocTypePublicIdentifierQuoted;
					doctype!.PublicIdentifier = string.Empty;
					doctype.PublicIdentifierQuote = c;
					quote = c;
					return null;
				case '>':
				if (logger != null)
					LogIssueAtPreviousCharacter (HtmlComplianceViolation.MissingDocTypePublicIdentifier, c);
					TokenizerState = HtmlTokenizerState.Data;
					doctype!.ForceQuirksMode = true;
					return EmitDocType ();
				default:
				if (logger != null)
					LogIssueAtPreviousCharacter (HtmlComplianceViolation.MissingQuoteBeforeDocTypePublicIdentifier, c);
					TokenizerState = HtmlTokenizerState.BogusDocType;
					doctype!.ForceQuirksMode = true;
					return null;
				}
			} while (true);
		}

		// 8.2.4.58 DOCTYPE public identifier (double-quoted) state
		HtmlToken? ReadDocTypePublicIdentifierQuoted ()
		{
			do {
				if (!TryRead (out char c)) {
					LogEndOfFile (HtmlComplianceViolation.EofInDocType);
					TokenizerState = HtmlTokenizerState.EndOfFile;
					doctype!.PublicIdentifier = name.ToString ();
					doctype.ForceQuirksMode = true;
					name.Length = 0;

					return EmitDocType ();
				}

				// Note: we save the data in case we hit a parse error and have to emit a data token
				data.Append (c);

				switch (c) {
				case '\0':
					LogNullCharacter ();
					name.Append ('\uFFFD');
					break;
				case '>':
				if (logger != null)
					LogIssueAtPreviousCharacter (HtmlComplianceViolation.AbruptDocTypePublicIdentifier, c);
					TokenizerState = HtmlTokenizerState.Data;
					doctype!.PublicIdentifier = name.ToString ();
					doctype.ForceQuirksMode = true;
					name.Length = 0;

					return EmitDocType ();
				default:
					if (c == quote) {
						TokenizerState = HtmlTokenizerState.AfterDocTypePublicIdentifier;
						quote = '\0';
						break;
					}

					name.Append (c);
					break;
				}
			} while (TokenizerState == HtmlTokenizerState.DocTypePublicIdentifierQuoted);

			doctype!.PublicIdentifier = name.ToString ();
			name.Length = 0;

			return null;
		}

		// 8.2.4.60 After DOCTYPE public identifier state
		HtmlToken? ReadAfterDocTypePublicIdentifier ()
		{
			if (!TryRead (out char c)) {
				LogEndOfFile (HtmlComplianceViolation.EofInDocType);
				TokenizerState = HtmlTokenizerState.EndOfFile;
				doctype!.ForceQuirksMode = true;
				return EmitDocType ();
			}

			// Note: we save the data in case we hit a parse error and have to emit a data token
			data.Append (c);

			switch (c) {
			case '\t': case '\r': case '\n': case '\f': case ' ':
				TokenizerState = HtmlTokenizerState.BetweenDocTypePublicAndSystemIdentifiers;
				break;
			case '>':
				TokenizerState = HtmlTokenizerState.Data;
				return EmitDocType ();
			case '"': case '\'':
			if (logger != null)
				LogIssueAtPreviousCharacter (HtmlComplianceViolation.MissingWhitespaceBetweenDocTypePublicAndSystemIdentifiers, c);
				TokenizerState = HtmlTokenizerState.DocTypeSystemIdentifierQuoted;
				doctype!.SystemIdentifier = string.Empty;
				doctype.SystemIdentifierQuote = c;
				quote = c;
				break;
			default:
			if (logger != null)
				LogIssueAtPreviousCharacter (HtmlComplianceViolation.MissingQuoteBeforeDocTypeSystemIdentifier, c);
				TokenizerState = HtmlTokenizerState.BogusDocType;
				doctype!.ForceQuirksMode = true;
				break;
			}

			return null;
		}

		// 8.2.4.61 Between DOCTYPE public and system identifiers state
		HtmlToken? ReadBetweenDocTypePublicAndSystemIdentifiers ()
		{
			do {
				if (!TryRead (out char c)) {
					LogEndOfFile (HtmlComplianceViolation.EofInDocType);
					TokenizerState = HtmlTokenizerState.EndOfFile;
					doctype!.ForceQuirksMode = true;
					return EmitDocType ();
				}

				// Note: we save the data in case we hit a parse error and have to emit a data token
				data.Append (c);

				switch (c) {
				case '\t': case '\r': case '\n': case '\f': case ' ':
					break;
				case '>':
					TokenizerState = HtmlTokenizerState.Data;
					return EmitDocType ();
				case '"': case '\'':
					TokenizerState = HtmlTokenizerState.DocTypeSystemIdentifierQuoted;
					doctype!.SystemIdentifier = string.Empty;
					doctype.SystemIdentifierQuote = c;
					quote = c;
					return null;
				default:
				if (logger != null)
					LogIssueAtPreviousCharacter (HtmlComplianceViolation.MissingQuoteBeforeDocTypeSystemIdentifier, c);
					TokenizerState = HtmlTokenizerState.BogusDocType;
					doctype!.ForceQuirksMode = true;
					return null;
				}
			} while (true);
		}

		// 8.2.4.62 After DOCTYPE system keyword state
		HtmlToken? ReadAfterDocTypeSystemKeyword ()
		{
			if (!TryRead (out char c)) {
				LogEndOfFile (HtmlComplianceViolation.EofInDocType);
				TokenizerState = HtmlTokenizerState.EndOfFile;
				doctype!.ForceQuirksMode = true;
				return EmitDocType ();
			}

			// Note: we save the data in case we hit a parse error and have to emit a data token
			data.Append (c);

			switch (c) {
			case '\t': case '\r': case '\n': case '\f': case ' ':
				TokenizerState = HtmlTokenizerState.BeforeDocTypeSystemIdentifier;
				break;
			case '"': case '\'':
			if (logger != null)
				LogIssueAtPreviousCharacter (HtmlComplianceViolation.MissingWhitespaceAfterDocTypeSystemKeyword, c);
				TokenizerState = HtmlTokenizerState.DocTypeSystemIdentifierQuoted;
				doctype!.SystemIdentifier = string.Empty;
				doctype.SystemIdentifierQuote = c;
				quote = c;
				break;
			case '>':
			if (logger != null)
				LogIssueAtPreviousCharacter (HtmlComplianceViolation.MissingDocTypeSystemIdentifier, c);
				TokenizerState = HtmlTokenizerState.Data;
				doctype!.ForceQuirksMode = true;
				return EmitDocType ();
			default:
			if (logger != null)
				LogIssueAtPreviousCharacter (HtmlComplianceViolation.MissingQuoteBeforeDocTypeSystemIdentifier, c);
				TokenizerState = HtmlTokenizerState.BogusDocType;
				doctype!.ForceQuirksMode = true;
				break;
			}

			return null;
		}

		// 8.2.4.63 Before DOCTYPE system identifier state
		HtmlToken? ReadBeforeDocTypeSystemIdentifier ()
		{
			do {
				if (!TryRead (out char c)) {
					LogEndOfFile (HtmlComplianceViolation.EofInDocType);
					TokenizerState = HtmlTokenizerState.EndOfFile;
					doctype!.ForceQuirksMode = true;
					return EmitDocType ();
				}

				// Note: we save the data in case we hit a parse error and have to emit a data token
				data.Append (c);

				switch (c) {
				case '\t': case '\r': case '\n': case '\f': case ' ':
					break;
				case '"': case '\'':
					TokenizerState = HtmlTokenizerState.DocTypeSystemIdentifierQuoted;
					doctype!.SystemIdentifier = string.Empty;
					doctype.SystemIdentifierQuote = c;
					quote = c;
					return null;
				case '>':
				if (logger != null)
					LogIssueAtPreviousCharacter (HtmlComplianceViolation.MissingDocTypeSystemIdentifier, c);
					TokenizerState = HtmlTokenizerState.Data;
					doctype!.ForceQuirksMode = true;
					return EmitDocType ();
				default:
				if (logger != null)
					LogIssueAtPreviousCharacter (HtmlComplianceViolation.MissingQuoteBeforeDocTypeSystemIdentifier, c);
					TokenizerState = HtmlTokenizerState.BogusDocType;
					doctype!.ForceQuirksMode = true;
					return null;
				}
			} while (true);
		}

		// 8.2.4.64 DOCTYPE system identifier (double-quoted) state
		HtmlToken? ReadDocTypeSystemIdentifierQuoted ()
		{
			do {
				if (!TryRead (out char c)) {
					LogEndOfFile (HtmlComplianceViolation.EofInDocType);
					TokenizerState = HtmlTokenizerState.EndOfFile;
					doctype!.SystemIdentifier = name.ToString ();
					doctype.ForceQuirksMode = true;
					name.Length = 0;

					return EmitDocType ();
				}

				// Note: we save the data in case we hit a parse error and have to emit a data token
				data.Append (c);

				switch (c) {
				case '\0':
					LogNullCharacter ();
					name.Append ('\uFFFD');
					break;
				case '>':
				if (logger != null)
					LogIssueAtPreviousCharacter (HtmlComplianceViolation.AbruptDocTypeSystemIdentifier, c);
					TokenizerState = HtmlTokenizerState.Data;
					doctype!.SystemIdentifier = name.ToString ();
					doctype.ForceQuirksMode = true;
					name.Length = 0;

					return EmitDocType ();
				default:
					if (c == quote) {
						TokenizerState = HtmlTokenizerState.AfterDocTypeSystemIdentifier;
						quote = '\0';
						break;
					}

					name.Append (c);
					break;
				}
			} while (TokenizerState == HtmlTokenizerState.DocTypeSystemIdentifierQuoted);

			doctype!.SystemIdentifier = name.ToString ();
			name.Length = 0;

			return null;
		}

		// 8.2.4.66 After DOCTYPE system identifier state
		HtmlToken? ReadAfterDocTypeSystemIdentifier ()
		{
			do {
				if (!TryRead (out char c)) {
					LogEndOfFile (HtmlComplianceViolation.EofInDocType);
					TokenizerState = HtmlTokenizerState.EndOfFile;
					doctype!.ForceQuirksMode = true;
					return EmitDocType ();
				}

				// Note: we save the data in case we hit a parse error and have to emit a data token
				data.Append (c);

				switch (c) {
				case '\t': case '\r': case '\n': case '\f': case ' ':
					break;
				case '>':
					TokenizerState = HtmlTokenizerState.Data;
					return EmitDocType ();
				default:
				if (logger != null)
					LogIssueAtPreviousCharacter (HtmlComplianceViolation.UnexpectedCharacterAfterDocTypeSystemIdentifier, c);
					TokenizerState = HtmlTokenizerState.BogusDocType;
					return null;
				}
			} while (true);
		}

		// 8.2.4.67 Bogus DOCTYPE state
		HtmlToken? ReadBogusDocType ()
		{
			do {
				if (!TryRead (out char c)) {
					// Note: unlike most DOCTYPE states, EOF in the bogus DOCTYPE state does not set force-quirks.
					TokenizerState = HtmlTokenizerState.EndOfFile;
					return EmitDocType ();
				}

				// Note: we save the data in case we hit a parse error and have to emit a data token
				data.Append (c);

				if (c == '>') {
					TokenizerState = HtmlTokenizerState.Data;
					return EmitDocType ();
				}

				if (c == '\0')
					LogNullCharacter ();
			} while (true);
		}

		// 8.2.4.68 CDATA section state
		HtmlToken? ReadCDataSection ()
		{
			do {
				while (bufferIndex < bufferEnd) {
					char c = buffer[bufferIndex++];

					if (c == '\n') {
						IncrementLineNumber ();
					} else {
						linePosition++;
					}

					if (cdataIndex >= 3) {
						data.Append (cdata[0]);
						cdata[0] = cdata[1];
						cdata[1] = cdata[2];
						cdata[2] = c;
					} else {
						cdata[cdataIndex++] = c;

						if (cdataIndex < 3)
							continue;
					}

					// Note: This also needs to be checked as soon as the first 3 characters have been read, otherwise an
					// empty CDATA section (<![CDATA[]]>) would not get terminated.
					if (cdata[0] == ']' && cdata[1] == ']' && cdata[2] == '>') {
						TokenizerState = HtmlTokenizerState.Data;
						cdataIndex = 0;

						if (treeConstruction.TracksCharacterData)
							ProcessCharacters (data.AsSpan ());

						return EmitCDataToken ();
					}
				}

				FillBuffer ();
			} while (!eof);

			LogEndOfFile (HtmlComplianceViolation.EofInCData);
			TokenizerState = HtmlTokenizerState.EndOfFile;

			data.Append (cdata, 0, cdataIndex);
			cdataIndex = 0;

			if (treeConstruction.TracksCharacterData)
				ProcessCharacters (data.AsSpan ());

			return EmitCDataToken ();
		}

		/// <summary>
		/// Read the next token.
		/// </summary>
		/// <remarks>
		/// Reads the next token.
		/// </remarks>
		/// <example>
		/// <code language="c#" source="Examples\TextConverterExamples.cs" region="HtmlTokenizer"/>
		/// </example>
		/// <returns><see langword="true" /> if the next token was read; otherwise, <see langword="false" />.</returns>
		/// <param name="token">The token that was read.</param>
		/// <exception cref="FormatException">A structural limit was exceeded and <see cref="LimitExceededBehavior"/>
		/// is <see cref="HtmlLimitExceededBehavior.Throw"/>.</exception>
		public bool ReadNextToken ([NotNullWhen (true)] out HtmlToken? token)
		{
			started = true;

			do {
				switch (TokenizerState) {
				case HtmlTokenizerState.Data:
					token = ReadData ();
					break;
				case HtmlTokenizerState.CharacterReferenceInData:
					token = ReadCharacterReferenceInData ();
					break;
				case HtmlTokenizerState.RcData:
					token = ReadRcData ();
					break;
				case HtmlTokenizerState.CharacterReferenceInRcData:
					token = ReadCharacterReferenceInRcData ();
					break;
				case HtmlTokenizerState.RawText:
					token = ReadRawText ();
					break;
				case HtmlTokenizerState.ScriptData:
					token = ReadScriptData ();
					break;
				case HtmlTokenizerState.PlainText:
					token = ReadPlainText ();
					break;
				case HtmlTokenizerState.TagOpen:
					token = ReadTagOpen ();
					break;
				case HtmlTokenizerState.EndTagOpen:
					token = ReadEndTagOpen ();
					break;
				case HtmlTokenizerState.TagName:
					token = ReadTagName ();
					break;
				case HtmlTokenizerState.RcDataLessThan:
					token = ReadRcDataLessThan ();
					break;
				case HtmlTokenizerState.RcDataEndTagOpen:
					token = ReadRcDataEndTagOpen ();
					break;
				case HtmlTokenizerState.RcDataEndTagName:
					token = ReadRcDataEndTagName ();
					break;
				case HtmlTokenizerState.RawTextLessThan:
					token = ReadRawTextLessThan ();
					break;
				case HtmlTokenizerState.RawTextEndTagOpen:
					token = ReadRawTextEndTagOpen ();
					break;
				case HtmlTokenizerState.RawTextEndTagName:
					token = ReadRawTextEndTagName ();
					break;
				case HtmlTokenizerState.ScriptDataLessThan:
					token = ReadScriptDataLessThan ();
					break;
				case HtmlTokenizerState.ScriptDataEndTagOpen:
					token = ReadScriptDataEndTagOpen ();
					break;
				case HtmlTokenizerState.ScriptDataEndTagName:
					token = ReadScriptDataEndTagName ();
					break;
				case HtmlTokenizerState.ScriptDataEscapeStart:
					token = ReadScriptDataEscapeStart ();
					break;
				case HtmlTokenizerState.ScriptDataEscapeStartDash:
					token = ReadScriptDataEscapeStartDash ();
					break;
				case HtmlTokenizerState.ScriptDataEscaped:
					token = ReadScriptDataEscaped ();
					break;
				case HtmlTokenizerState.ScriptDataEscapedDash:
					token = ReadScriptDataEscapedDash ();
					break;
				case HtmlTokenizerState.ScriptDataEscapedDashDash:
					token = ReadScriptDataEscapedDashDash ();
					break;
				case HtmlTokenizerState.ScriptDataEscapedLessThan:
					token = ReadScriptDataEscapedLessThan ();
					break;
				case HtmlTokenizerState.ScriptDataEscapedEndTagOpen:
					token = ReadScriptDataEscapedEndTagOpen ();
					break;
				case HtmlTokenizerState.ScriptDataEscapedEndTagName:
					token = ReadScriptDataEscapedEndTagName ();
					break;
				case HtmlTokenizerState.ScriptDataDoubleEscapeStart:
					token = ReadScriptDataDoubleEscapeStart ();
					break;
				case HtmlTokenizerState.ScriptDataDoubleEscaped:
					token = ReadScriptDataDoubleEscaped ();
					break;
				case HtmlTokenizerState.ScriptDataDoubleEscapedDash:
					token = ReadScriptDataDoubleEscapedDash ();
					break;
				case HtmlTokenizerState.ScriptDataDoubleEscapedDashDash:
					token = ReadScriptDataDoubleEscapedDashDash ();
					break;
				case HtmlTokenizerState.ScriptDataDoubleEscapedLessThan:
					token = ReadScriptDataDoubleEscapedLessThan ();
					break;
				case HtmlTokenizerState.ScriptDataDoubleEscapeEnd:
					token = ReadScriptDataDoubleEscapeEnd ();
					break;
				case HtmlTokenizerState.BeforeAttributeName:
					token = ReadBeforeAttributeName ();
					break;
				case HtmlTokenizerState.AttributeName:
					token = ReadAttributeName ();
					break;
				case HtmlTokenizerState.AfterAttributeName:
					token = ReadAfterAttributeName ();
					break;
				case HtmlTokenizerState.BeforeAttributeValue:
					token = ReadBeforeAttributeValue ();
					break;
				case HtmlTokenizerState.AttributeValueDoubleQuoted:
					token = ReadAttributeValueDoubleQuoted ();
					break;
				case HtmlTokenizerState.AttributeValueSingleQuoted:
					token = ReadAttributeValueSingleQuoted ();
					break;
				case HtmlTokenizerState.AttributeValueUnquoted:
					token = ReadAttributeValueUnquoted ();
					break;
				case HtmlTokenizerState.CharacterReferenceInAttributeValue:
					token = ReadCharacterReferenceInAttributeValue ();
					break;
				case HtmlTokenizerState.AfterAttributeValueQuoted:
					token = ReadAfterAttributeValueQuoted ();
					break;
				case HtmlTokenizerState.SelfClosingStartTag:
					token = ReadSelfClosingStartTag ();
					break;
				case HtmlTokenizerState.BogusComment:
					token = ReadBogusComment ();
					break;
				case HtmlTokenizerState.MarkupDeclarationOpen:
					token = ReadMarkupDeclarationOpen ();
					break;
				case HtmlTokenizerState.CommentStart:
					token = ReadCommentStart ();
					break;
				case HtmlTokenizerState.CommentStartDash:
					token = ReadCommentStartDash ();
					break;
				case HtmlTokenizerState.Comment:
					token = ReadComment ();
					break;
				case HtmlTokenizerState.CommentEndDash:
					token = ReadCommentEndDash ();
					break;
				case HtmlTokenizerState.CommentEnd:
					token = ReadCommentEnd ();
					break;
				case HtmlTokenizerState.CommentEndBang:
					token = ReadCommentEndBang ();
					break;
				case HtmlTokenizerState.DocType:
					token = ReadDocType ();
					break;
				case HtmlTokenizerState.BeforeDocTypeName:
					token = ReadBeforeDocTypeName ();
					break;
				case HtmlTokenizerState.DocTypeName:
					token = ReadDocTypeName ();
					break;
				case HtmlTokenizerState.AfterDocTypeName:
					token = ReadAfterDocTypeName ();
					break;
				case HtmlTokenizerState.AfterDocTypePublicKeyword:
					token = ReadAfterDocTypePublicKeyword ();
					break;
				case HtmlTokenizerState.BeforeDocTypePublicIdentifier:
					token = ReadBeforeDocTypePublicIdentifier ();
					break;
				case HtmlTokenizerState.DocTypePublicIdentifierQuoted:
					token = ReadDocTypePublicIdentifierQuoted ();
					break;
				case HtmlTokenizerState.AfterDocTypePublicIdentifier:
					token = ReadAfterDocTypePublicIdentifier ();
					break;
				case HtmlTokenizerState.BetweenDocTypePublicAndSystemIdentifiers:
					token = ReadBetweenDocTypePublicAndSystemIdentifiers ();
					break;
				case HtmlTokenizerState.AfterDocTypeSystemKeyword:
					token = ReadAfterDocTypeSystemKeyword ();
					break;
				case HtmlTokenizerState.BeforeDocTypeSystemIdentifier:
					token = ReadBeforeDocTypeSystemIdentifier ();
					break;
				case HtmlTokenizerState.DocTypeSystemIdentifierQuoted:
					token = ReadDocTypeSystemIdentifierQuoted ();
					break;
				case HtmlTokenizerState.AfterDocTypeSystemIdentifier:
					token = ReadAfterDocTypeSystemIdentifier ();
					break;
				case HtmlTokenizerState.BogusDocType:
					token = ReadBogusDocType ();
					break;
				case HtmlTokenizerState.CDataSection:
					token = ReadCDataSection ();
					break;
				case HtmlTokenizerState.EndOfFile:
				default:
					token = null;
					return false;
				}
			} while (token is null);

			return true;
		}
	}
}
