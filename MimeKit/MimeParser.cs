//
// MimeParser.cs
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
using System.Threading;
using System.Threading.Tasks;
using System.Collections.Generic;

using MimeKit.IO;
using MimeKit.Utils;

namespace MimeKit {
	/// <summary>
	/// A MIME message and entity parser.
	/// </summary>
	/// <remarks>
	/// <para>A MIME parser is used to parse <see cref="MimeMessage"/> and
	/// <see cref="MimeEntity"/> objects from arbitrary streams.</para>
	/// <para>The parser is built on top of a <see cref="MimeReader"/>, and the protected <c>On*</c> methods
	/// mirror the <see cref="MimeReader"/> callbacks so that subclasses can observe the parsing process (for
	/// example, to record the stream offsets of each entity). Overrides must call the base implementation
	/// or the parser will not be able to construct the resulting <see cref="MimeMessage"/> or
	/// <see cref="MimeEntity"/>.</para>
	/// </remarks>
	public partial class MimeParser : IMimeParser
	{
		readonly Stack<object> stack = new Stack<object> ();
		readonly Reader reader;

		// Mbox state
		byte[]? mboxMarkerBuffer;
		long mboxMarkerOffset;
		int mboxMarkerLength;

		// Current MimeMessage/MimeEntity Header state
		readonly List<Header> headers = new List<Header> ();
		byte[]? preHeaderBuffer;
		int preHeaderLength;

		byte[]? rawBoundary;

		// MimePart content and Multipart preamble/epilogue state
		Stream? content;

		bool parsingMessageHeaders;
		bool hasBodySeparator;
		int depth;

		MimeContentStorage storage;

		/// <summary>
		/// Initialize a new instance of the <see cref="MimeParser"/> class.
		/// </summary>
		/// <remarks>
		/// <para>Creates a new <see cref="MimeParser"/> that will parse the specified stream.</para>
		/// <para><see cref="MimeContentStorage.Memory"/> copies MIME part content into memory (the default).
		/// <see cref="MimeContentStorage.Source"/> references content in the seekable input stream instead.
		/// The caller owns the stream in both modes. With Source, keep it open and its contents unchanged
		/// while the parsed content is in use. Disposing parsed messages or entities does not close the input stream.</para>
		/// </remarks>
		/// <param name="stream">The stream to parse.</param>
		/// <param name="format">The format of the stream.</param>
		/// <param name="storage">The storage used for parsed MIME part content.</param>
		/// <exception cref="System.ArgumentOutOfRangeException">
		/// <paramref name="format"/> or <paramref name="storage"/> is not a valid value.
		/// </exception>
		/// <exception cref="System.ArgumentException">
		/// <paramref name="storage"/> is <see cref="MimeContentStorage.Source"/> and <paramref name="stream"/> is not seekable.
		/// </exception>
		/// <exception cref="System.ArgumentNullException">
		/// <paramref name="stream"/> is <see langword="null"/>.
		/// </exception>
		public MimeParser (Stream stream, MimeFormat format, MimeContentStorage storage = MimeContentStorage.Memory) : this (ParserOptions.Default, stream, format, storage)
		{
		}

		/// <summary>
		/// Initialize a new instance of the <see cref="MimeParser"/> class.
		/// </summary>
		/// <remarks>
		/// <para>Creates a new <see cref="MimeParser"/> that will parse the specified stream.</para>
		/// <para><see cref="MimeContentStorage.Memory"/> copies MIME part content into memory (the default).
		/// <see cref="MimeContentStorage.Source"/> references content in the seekable input stream instead.
		/// The caller owns the stream in both modes. With Source, keep it open and its contents unchanged
		/// while the parsed content is in use. Disposing parsed messages or entities does not close the input stream.</para>
		/// </remarks>
		/// <param name="stream">The stream to parse.</param>
		/// <param name="storage">The storage used for parsed MIME part content.</param>
		/// <exception cref="System.ArgumentOutOfRangeException">
		/// <paramref name="storage"/> is not a valid value.
		/// </exception>
		/// <exception cref="System.ArgumentException">
		/// <paramref name="storage"/> is <see cref="MimeContentStorage.Source"/> and <paramref name="stream"/> is not seekable.
		/// </exception>
		/// <exception cref="System.ArgumentNullException">
		/// <paramref name="stream"/> is <see langword="null"/>.
		/// </exception>
		public MimeParser (Stream stream, MimeContentStorage storage = MimeContentStorage.Memory) : this (ParserOptions.Default, stream, MimeFormat.Default, storage)
		{
		}

		/// <summary>
		/// Initialize a new instance of the <see cref="MimeParser"/> class.
		/// </summary>
		/// <remarks>
		/// <para>Creates a new <see cref="MimeParser"/> that will parse the specified stream.</para>
		/// <para><see cref="MimeContentStorage.Memory"/> copies MIME part content into memory (the default).
		/// <see cref="MimeContentStorage.Source"/> references content in the seekable input stream instead.
		/// The caller owns the stream in both modes. With Source, keep it open and its contents unchanged
		/// while the parsed content is in use. Disposing parsed messages or entities does not close the input stream.</para>
		/// </remarks>
		/// <param name="options">The parser options.</param>
		/// <param name="stream">The stream to parse.</param>
		/// <param name="storage">The storage used for parsed MIME part content.</param>
		/// <exception cref="System.ArgumentOutOfRangeException">
		/// <paramref name="storage"/> is not a valid value.
		/// </exception>
		/// <exception cref="System.ArgumentException">
		/// <paramref name="storage"/> is <see cref="MimeContentStorage.Source"/> and <paramref name="stream"/> is not seekable.
		/// </exception>
		/// <exception cref="System.ArgumentNullException">
		/// <para><paramref name="options"/> is <see langword="null"/>.</para>
		/// <para>-or-</para>
		/// <para><paramref name="stream"/> is <see langword="null"/>.</para>
		/// </exception>
		public MimeParser (ParserOptions options, Stream stream, MimeContentStorage storage = MimeContentStorage.Memory) : this (options, stream, MimeFormat.Default, storage)
		{
		}

		/// <summary>
		/// Initialize a new instance of the <see cref="MimeParser"/> class.
		/// </summary>
		/// <remarks>
		/// <para>Creates a new <see cref="MimeParser"/> that will parse the specified stream.</para>
		/// <para><see cref="MimeContentStorage.Memory"/> copies MIME part content into memory (the default).
		/// <see cref="MimeContentStorage.Source"/> references content in the seekable input stream instead.
		/// The caller owns the stream in both modes. With Source, keep it open and its contents unchanged
		/// while the parsed content is in use. Disposing parsed messages or entities does not close the input stream.</para>
		/// </remarks>
		/// <param name="options">The parser options.</param>
		/// <param name="stream">The stream to parse.</param>
		/// <param name="format">The format of the stream.</param>
		/// <param name="storage">The storage used for parsed MIME part content.</param>
		/// <exception cref="System.ArgumentOutOfRangeException">
		/// <paramref name="format"/> or <paramref name="storage"/> is not a valid value.
		/// </exception>
		/// <exception cref="System.ArgumentException">
		/// <paramref name="storage"/> is <see cref="MimeContentStorage.Source"/> and <paramref name="stream"/> is not seekable.
		/// </exception>
		/// <exception cref="System.ArgumentNullException">
		/// <para><paramref name="options"/> is <see langword="null"/>.</para>
		/// <para>-or-</para>
		/// <para><paramref name="stream"/> is <see langword="null"/>.</para>
		/// </exception>
		public MimeParser (ParserOptions options, Stream stream, MimeFormat format, MimeContentStorage storage = MimeContentStorage.Memory)
		{
			ArgumentValidator.Validate (stream, format, storage);

			reader = new Reader (this, options, stream, format);

			OnSetStream (format, storage);
		}

		/// <summary>
		/// Get or set the parser options.
		/// </summary>
		/// <remarks>
		/// Gets or sets the parser options.
		/// </remarks>
		/// <value>The parser options.</value>
		/// <exception cref="System.ArgumentNullException">
		/// <paramref name="value"/> is <see langword="null"/>.
		/// </exception>
		public ParserOptions Options {
			get { return reader.Options; }
			set { reader.Options = value; }
		}

		/// <summary>
		/// Get a value indicating whether the parser has reached the end of the input stream.
		/// </summary>
		/// <remarks>
		/// Gets a value indicating whether the parser has reached the end of the input stream.
		/// </remarks>
		/// <value><see langword="true" /> if this parser has reached the end of the input stream;
		/// otherwise, <see langword="false" />.</value>
		public bool IsEndOfStream {
			get { return reader.IsEndOfStream; }
		}

		/// <summary>
		/// Get the current position of the parser within the stream.
		/// </summary>
		/// <remarks>
		/// Gets the current position of the parser within the stream.
		/// </remarks>
		/// <value>The stream offset.</value>
		public long Position {
			get { return reader.Position; }
		}

		/// <summary>
		/// Get or set the logger to use for reporting MIME compliance violations.
		/// </summary>
		/// <remarks>
		/// <para>Gets or sets the logger to use for reporting MIME compliance violations.</para>
		/// <para>When no logger is set, no compliance checks are performed at all. When a logger is
		/// set, <see cref="ComplianceOptions"/> controls which checks are performed and how the
		/// violations that they detect are reported.</para>
		/// </remarks>
		/// <value>The MIME compliance logger.</value>
		public IMimeComplianceLogger? ComplianceLogger {
			get { return reader.ComplianceLogger; }
			set { reader.ComplianceLogger = value; }
		}

		/// <summary>
		/// Get or set the options that control how MIME compliance violations are reported.
		/// </summary>
		/// <remarks>
		/// <para>Gets or sets the options that control how MIME compliance violations are reported to
		/// the <see cref="ComplianceLogger"/>.</para>
		/// <para>The options are read at the start of each parse operation, so changes made while a
		/// message is being parsed take effect from the next parse operation.</para>
		/// </remarks>
		/// <value>The MIME compliance options.</value>
		/// <exception cref="System.ArgumentNullException">
		/// <paramref name="value"/> is <see langword="null"/>.
		/// </exception>
		public MimeComplianceOptions ComplianceOptions {
			get { return reader.ComplianceOptions; }
			set { reader.ComplianceOptions = value; }
		}

		/// <summary>
		/// Get the mbox marker stream offset for the most recently parsed message.
		/// </summary>
		/// <remarks>
		/// <para>Gets the mbox marker stream offset for the most recently parsed message.</para>
		/// <para>If the <see cref="IMimeParser"/> was not initialized to parse the <see cref="MimeFormat.Mbox"/> format or if
		/// the most recent call to <see cref="ParseMessage(CancellationToken)"/> or <see cref="ParseMessageAsync(CancellationToken)"/>
		/// was not successful, then this property will return <c>-1</c>.</para>
		/// </remarks>
		/// <example>
		/// <code language="c#" source="Examples\MimeParserExamples.cs" region="ParseMbox" />
		/// </example>
		/// <value>The mbox marker stream offset.</value>
		public long MboxMarkerOffset {
			get { return mboxMarkerOffset; }
		}

		/// <summary>
		/// Get the mbox marker for the most recently parsed message.
		/// </summary>
		/// <remarks>
		/// <para>Gets the mbox marker for the most recently parsed message.</para>
		/// <para>If the <see cref="MimeParser"/> was not initialized to parse the <see cref="MimeFormat.Mbox"/> format or if
		/// the most recent call to <see cref="ParseMessage(CancellationToken)"/> or <see cref="ParseMessageAsync(CancellationToken)"/>
		/// was not successful, then this property will return <see langword="null"/>.</para>
		/// </remarks>
		/// <example>
		/// <code language="c#" source="Examples\MimeParserExamples.cs" region="ParseMbox" />
		/// </example>
		/// <value>The mbox marker.</value>
		public string? MboxMarker {
			get { return mboxMarkerOffset != -1 ? Encoding.UTF8.GetString (mboxMarkerBuffer!, 0, mboxMarkerLength) : null; }
		}

		void OnSetStream (MimeFormat format, MimeContentStorage storage)
		{
			this.storage = storage;

			mboxMarkerOffset = -1;

			if (format == MimeFormat.Mbox && mboxMarkerBuffer is null)
				mboxMarkerBuffer = new byte[64];
		}

		/// <summary>
		/// Set the stream to parse.
		/// </summary>
		/// <remarks>
		/// <para>Sets the stream to parse.</para>
		/// <para><see cref="MimeContentStorage.Memory"/> copies MIME part content into memory (the default).
		/// <see cref="MimeContentStorage.Source"/> references content in the seekable input stream instead.
		/// The caller owns the stream in both modes. With Source, keep it open and its contents unchanged
		/// while the parsed content is in use. Disposing parsed messages or entities does not close the input stream.</para>
		/// </remarks>
		/// <param name="stream">The stream to parse.</param>
		/// <param name="format">The format of the stream.</param>
		/// <param name="storage">The storage used for parsed MIME part content.</param>
		/// <exception cref="System.ArgumentOutOfRangeException">
		/// <paramref name="format"/> or <paramref name="storage"/> is not a valid value.
		/// </exception>
		/// <exception cref="System.ArgumentException">
		/// <paramref name="storage"/> is <see cref="MimeContentStorage.Source"/> and <paramref name="stream"/> is not seekable.
		/// </exception>
		/// <exception cref="System.ArgumentNullException">
		/// <paramref name="stream"/> is <see langword="null"/>.
		/// </exception>
		public void SetStream (Stream stream, MimeFormat format, MimeContentStorage storage)
		{
			ArgumentValidator.Validate (stream, format, storage);

			reader.SetStream (stream, format);

			OnSetStream (format, storage);
		}

		/// <summary>
		/// Set the stream to parse.
		/// </summary>
		/// <remarks>
		/// Sets the stream to parse, copying MIME part content into memory.
		/// </remarks>
		/// <param name="stream">The stream to parse.</param>
		/// <param name="format">The format of the stream.</param>
		/// <exception cref="System.ArgumentOutOfRangeException">
		/// <paramref name="format"/> is not a valid value.
		/// </exception>
		/// <exception cref="System.ArgumentNullException">
		/// <paramref name="stream"/> is <see langword="null"/>.
		/// </exception>
		public virtual void SetStream (Stream stream, MimeFormat format = MimeFormat.Default)
		{
			SetStream (stream, format, MimeContentStorage.Memory);
		}

		/// <summary>
		/// Set the stream to parse.
		/// </summary>
		/// <remarks>
		/// <para>Sets the stream to parse.</para>
		/// <para><see cref="MimeContentStorage.Memory"/> copies MIME part content into memory (the default).
		/// <see cref="MimeContentStorage.Source"/> references content in the seekable input stream instead.
		/// The caller owns the stream in both modes. With Source, keep it open and its contents unchanged
		/// while the parsed content is in use. Disposing parsed messages or entities does not close the input stream.</para>
		/// </remarks>
		/// <param name="stream">The stream to parse.</param>
		/// <param name="storage">The storage used for parsed MIME part content.</param>
		/// <exception cref="System.ArgumentOutOfRangeException">
		/// <paramref name="storage"/> is not a valid value.
		/// </exception>
		/// <exception cref="System.ArgumentException">
		/// <paramref name="storage"/> is <see cref="MimeContentStorage.Source"/> and <paramref name="stream"/> is not seekable.
		/// </exception>
		/// <exception cref="System.ArgumentNullException">
		/// <paramref name="stream"/> is <see langword="null"/>.
		/// </exception>
		public void SetStream (Stream stream, MimeContentStorage storage)
		{
			SetStream (stream, MimeFormat.Default, storage);
		}

		void PushEntity (MimeEntity entity)
		{
			if (stack.Count > 0) {
				var parent = stack.Peek ();

				if (parent is Multipart multipart) {
					multipart.AddInternal (entity, rawBoundary);
					rawBoundary = null;
				} else if (parent is MimeMessage message) {
					message.Body = entity;
				}
			}

			stack.Push (entity);
		}

		void PopEntity ()
		{
			if (stack.Count > 1)
				stack.Pop ();
		}

		#region Mbox Events

		/// <summary>
		/// Called when an Mbox marker is encountered in the stream.
		/// </summary>
		/// <remarks>
		/// <para>When the stream is specified to be in <see cref="MimeFormat.Mbox"/> format, this method will be called whenever the parser encounters an Mbox marker.</para>
		/// <para>It is not necessary to override this method unless it is desirable to track the offsets of mbox markers within a stream or to extract the mbox marker itself.</para>
		/// </remarks>
		/// <param name="beginOffset">The offset into the stream where the mbox marker begins.</param>
		/// <param name="lineNumber">The line number where the mbox marker exists within the stream.</param>
		/// <param name="cancellationToken">The cancellation token.</param>
		protected virtual void OnMboxMarkerBegin (long beginOffset, int lineNumber, CancellationToken cancellationToken)
		{
			mboxMarkerOffset = beginOffset;
			mboxMarkerLength = 0;
		}

		/// <summary>
		/// Called when an Mbox marker is encountered in the stream.
		/// </summary>
		/// <remarks>
		/// <para>When the stream is specified to be in <see cref="MimeFormat.Mbox"/> format, this method will be called whenever the parser encounters an Mbox marker.</para>
		/// <para>It is not necessary to override this method unless it is desirable to track the offsets of mbox markers within a stream or to extract the mbox marker itself.</para>
		/// </remarks>
		/// <returns>An asynchronous task context.</returns>
		/// <param name="beginOffset">The offset into the stream where the mbox marker begins.</param>
		/// <param name="lineNumber">The line number where the mbox marker exists within the stream.</param>
		/// <param name="cancellationToken">The cancellation token.</param>
		protected virtual Task OnMboxMarkerBeginAsync (long beginOffset, int lineNumber, CancellationToken cancellationToken)
		{
			OnMboxMarkerBegin (beginOffset, lineNumber, cancellationToken);
			return Task.CompletedTask;
		}

		/// <summary>
		/// Called when an Mbox marker is encountered in the stream.
		/// </summary>
		/// <remarks>
		/// <para>When the stream is specified to be in <see cref="MimeFormat.Mbox"/> format, this method will be called whenever the parser encounters an Mbox marker.</para>
		/// <para>It is not necessary to override this method unless it is desirable to track the offsets of mbox markers within a stream or to extract the mbox marker itself.</para>
		/// </remarks>
		/// <param name="buffer">The buffer containing the mbox marker.</param>
		/// <param name="startIndex">The index denoting the starting position of the mbox marker within the buffer.</param>
		/// <param name="count">The length of the mbox marker within the buffer, in bytes.</param>
		/// <param name="cancellationToken">The cancellation token.</param>
		protected virtual void OnMboxMarkerRead (byte[] buffer, int startIndex, int count, CancellationToken cancellationToken)
		{
			int needed = mboxMarkerLength + count;

			if (mboxMarkerBuffer!.Length < needed)
				Array.Resize (ref mboxMarkerBuffer, needed);

			Buffer.BlockCopy (buffer, startIndex, mboxMarkerBuffer, mboxMarkerLength, count);
			mboxMarkerLength += count;
		}

		/// <summary>
		/// Called when an Mbox marker is encountered in the stream.
		/// </summary>
		/// <remarks>
		/// <para>When the stream is specified to be in <see cref="MimeFormat.Mbox"/> format, this method will be called whenever the parser encounters an Mbox marker.</para>
		/// <para>It is not necessary to override this method unless it is desirable to track the offsets of mbox markers within a stream or to extract the mbox marker itself.</para>
		/// </remarks>
		/// <returns>An asynchronous task context.</returns>
		/// <param name="buffer">The buffer containing the mbox marker.</param>
		/// <param name="startIndex">The index denoting the starting position of the mbox marker within the buffer.</param>
		/// <param name="count">The length of the mbox marker within the buffer, in bytes.</param>
		/// <param name="cancellationToken">The cancellation token.</param>
		protected virtual Task OnMboxMarkerReadAsync (byte[] buffer, int startIndex, int count, CancellationToken cancellationToken)
		{
			OnMboxMarkerRead (buffer, startIndex, count, cancellationToken);
			return Task.CompletedTask;
		}

		/// <summary>
		/// Called when the end of an Mbox marker is encountered in the stream.
		/// </summary>
		/// <remarks>
		/// <para>When the stream is specified to be in <see cref="MimeFormat.Mbox"/> format, this method will be called whenever the parser encounters the end of an Mbox marker.</para>
		/// <para>It is not necessary to override this method unless it is desirable to track the offsets of mbox markers within a stream or to extract the mbox marker itself.</para>
		/// </remarks>
		/// <param name="beginOffset">The offset into the stream where the mbox marker begins.</param>
		/// <param name="lineNumber">The line number where the mbox marker exists within the stream.</param>
		/// <param name="endOffset">The offset into the stream where the mbox marker ends.</param>
		/// <param name="cancellationToken">The cancellation token.</param>
		protected virtual void OnMboxMarkerEnd (long beginOffset, int lineNumber, long endOffset, CancellationToken cancellationToken)
		{
		}

		/// <summary>
		/// Called when the end of an Mbox marker is encountered in the stream.
		/// </summary>
		/// <remarks>
		/// <para>When the stream is specified to be in <see cref="MimeFormat.Mbox"/> format, this method will be called whenever the parser encounters the end of an Mbox marker.</para>
		/// <para>It is not necessary to override this method unless it is desirable to track the offsets of mbox markers within a stream or to extract the mbox marker itself.</para>
		/// </remarks>
		/// <returns>An asynchronous task context.</returns>
		/// <param name="beginOffset">The offset into the stream where the mbox marker begins.</param>
		/// <param name="lineNumber">The line number where the mbox marker exists within the stream.</param>
		/// <param name="endOffset">The offset into the stream where the mbox marker ends.</param>
		/// <param name="cancellationToken">The cancellation token.</param>
		protected virtual Task OnMboxMarkerEndAsync (long beginOffset, int lineNumber, long endOffset, CancellationToken cancellationToken)
		{
			OnMboxMarkerEnd (beginOffset, lineNumber, endOffset, cancellationToken);
			return Task.CompletedTask;
		}

		#endregion Mbox Events

		#region Header Events

		/// <summary>
		/// Called when the beginning of a list of headers is encountered in the stream.
		/// </summary>
		/// <remarks>
		/// <para>Called when the beginning of a list of headers is encountered in the stream.</para>
		/// <para>This method is always paired with a corresponding call to <see cref="OnHeadersEnd"/> when the end of the list of headers are found.</para>
		/// </remarks>
		/// <param name="beginOffset">The offset into the stream where the headers begin.</param>
		/// <param name="beginLineNumber">The line number where the list of headers begin.</param>
		/// <param name="cancellationToken">The cancellation token.</param>
		protected virtual void OnHeadersBegin (long beginOffset, int beginLineNumber, CancellationToken cancellationToken)
		{
			headers.Clear ();
			preHeaderLength = 0;
			hasBodySeparator = false;
		}

		/// <summary>
		/// Called when the beginning of a list of headers is encountered in the stream.
		/// </summary>
		/// <remarks>
		/// <para>Called when the beginning of a list of headers is encountered in the stream.</para>
		/// <para>This method is always paired with a corresponding call to <see cref="OnHeadersEndAsync"/> when the end of the list of headers are found.</para>
		/// </remarks>
		/// <returns>An asynchronous task context.</returns>
		/// <param name="beginOffset">The offset into the stream where the headers begin.</param>
		/// <param name="beginLineNumber">The line number where the list of headers begin.</param>
		/// <param name="cancellationToken">The cancellation token.</param>
		protected virtual Task OnHeadersBeginAsync (long beginOffset, int beginLineNumber, CancellationToken cancellationToken)
		{
			OnHeadersBegin (beginOffset, beginLineNumber, cancellationToken);
			return Task.CompletedTask;
		}

		/// <summary>
		/// Called when a message or MIME part header is read from the stream.
		/// </summary>
		/// <remarks>
		/// This method will be called whenever a message or MIME part header is encountered within the stream.
		/// </remarks>
		/// <param name="header">The header that was read from the stream.</param>
		/// <param name="beginLineNumber">The line number where the header exists within the stream.</param>
		/// <param name="cancellationToken">The cancellation token.</param>
		protected virtual void OnHeaderRead (Header header, int beginLineNumber, CancellationToken cancellationToken)
		{
			if (parsingMessageHeaders && header.IsInvalid && headers.Count == 0) {
				int length = header.RawField.Length;

				if (length > MimeReader.MaxArrayLength - preHeaderLength)
					throw new FormatException ("The combined pre-header length exceeds the maximum buffer size.");

				int required = preHeaderLength + length;

				if (preHeaderBuffer is null)
					preHeaderBuffer = new byte[required];
				else if (required > preHeaderBuffer.Length)
					Array.Resize (ref preHeaderBuffer, MimeReader.NextGrowSize (preHeaderBuffer.Length, required));

				Buffer.BlockCopy (header.RawField, 0, preHeaderBuffer, preHeaderLength, length);
				preHeaderLength = required;
			} else {
				headers.Add (header);
			}
		}

		/// <summary>
		/// Called when a message or MIME part header is read from the stream.
		/// </summary>
		/// <remarks>
		/// This method will be called whenever a message or MIME part header is encountered within the stream.
		/// </remarks>
		/// <returns>An asynchronous task context.</returns>
		/// <param name="header">The header that was read from the stream.</param>
		/// <param name="beginLineNumber">The line number where the header exists within the stream.</param>
		/// <param name="cancellationToken">The cancellation token.</param>
		protected virtual Task OnHeaderReadAsync (Header header, int beginLineNumber, CancellationToken cancellationToken)
		{
			OnHeaderRead (header, beginLineNumber, cancellationToken);
			return Task.CompletedTask;
		}

		/// <summary>
		/// Called when the end of a list of headers is encountered in the stream.
		/// </summary>
		/// <remarks>
		/// <para>Called when the end of a list of headers is encountered in the stream.</para>
		/// <para>This method is always paired with a corresponding call to <see cref="OnHeadersBegin"/>.</para>
		/// </remarks>
		/// <param name="beginOffset">The offset into the stream where the headers began.</param>
		/// <param name="beginLineNumber">The line number where the list of headers began.</param>
		/// <param name="endOffset">The offset into the stream where the list of headers ended.</param>
		/// <param name="endLineNumber">The line number headers where the list of headers ended.</param>
		/// <param name="cancellationToken">The cancellation token.</param>
		protected virtual void OnHeadersEnd (long beginOffset, int beginLineNumber, long endOffset, int endLineNumber, CancellationToken cancellationToken)
		{
			parsingMessageHeaders = false;
		}

		/// <summary>
		/// Called when the end of a list of headers is encountered in the stream.
		/// </summary>
		/// <remarks>
		/// <para>Called when the end of a list of headers is encountered in the stream.</para>
		/// <para>This method is always paired with a corresponding call to <see cref="OnHeadersBeginAsync"/>.</para>
		/// </remarks>
		/// <returns>An asynchronous task context.</returns>
		/// <param name="beginOffset">The offset into the stream where the headers began.</param>
		/// <param name="beginLineNumber">The line number where the list of headers began.</param>
		/// <param name="endOffset">The offset into the stream where the list of headers ended.</param>
		/// <param name="endLineNumber">The line number headers where the list of headers ended.</param>
		/// <param name="cancellationToken">The cancellation token.</param>
		protected virtual Task OnHeadersEndAsync (long beginOffset, int beginLineNumber, long endOffset, int endLineNumber, CancellationToken cancellationToken)
		{
			OnHeadersEnd (beginOffset, beginLineNumber, endOffset, endLineNumber, cancellationToken);
			return Task.CompletedTask;
		}

		/// <summary>
		/// Called when the body separator is encountered in the stream.
		/// </summary>
		/// <remarks>
		/// <para>Called when the body separator is encountered in the stream.</para>
		/// <para>This method is always called before <see cref="OnHeadersEnd"/> if a body separator is found.</para>
		/// </remarks>
		/// <param name="beginOffset">The offset into the stream where the body separator began.</param>
		/// <param name="lineNumber">The line number where the body separator was found.</param>
		/// <param name="endOffset">The offset into the stream where the body separator ended.</param>
		/// <param name="cancellationToken">The cancellation token.</param>
		protected virtual void OnBodySeparator (long beginOffset, int lineNumber, long endOffset, CancellationToken cancellationToken)
		{
			hasBodySeparator = true;
		}

		/// <summary>
		/// Called when the body separator is encountered in the stream.
		/// </summary>
		/// <remarks>
		/// <para>Called when the body separator is encountered in the stream.</para>
		/// <para>This method is always called before <see cref="OnHeadersEndAsync"/> if a body separator is found.</para>
		/// </remarks>
		/// <returns>An asynchronous task context.</returns>
		/// <param name="beginOffset">The offset into the stream where the body separator began.</param>
		/// <param name="lineNumber">The line number where the body separator was found.</param>
		/// <param name="endOffset">The offset into the stream where the body separator ended.</param>
		/// <param name="cancellationToken">The cancellation token.</param>
		protected virtual Task OnBodySeparatorAsync (long beginOffset, int lineNumber, long endOffset, CancellationToken cancellationToken)
		{
			OnBodySeparator (beginOffset, lineNumber, endOffset, cancellationToken);
			return Task.CompletedTask;
		}

		#endregion Header Events

		#region MimeMessage Events

		/// <summary>
		/// Called when the beginning of a message is encountered in the stream.
		/// </summary>
		/// <remarks>
		/// <para>Called when the beginning of a message is encountered in the stream.</para>
		/// <para>This method is always paired with a corresponding call to <see cref="OnMimeMessageEnd"/> when the end of the message is found.</para>
		/// </remarks>
		/// <param name="beginOffset">The offset into the stream where the message begins.</param>
		/// <param name="beginLineNumber">The line number where the message begins.</param>
		/// <param name="cancellationToken">The cancellation token.</param>
		protected virtual void OnMimeMessageBegin (long beginOffset, int beginLineNumber, CancellationToken cancellationToken)
		{
			var message = new MimeMessage (Options, headers, RfcComplianceMode.Loose);

			if (preHeaderLength > 0) {
				message.MboxMarker = new byte[preHeaderLength];
				Buffer.BlockCopy (preHeaderBuffer!, 0, message.MboxMarker, 0, preHeaderLength);
			}

			if (stack.Count > 0) {
				var rfc822 = (MessagePart) stack.Peek ();

				rfc822.Message = message;
			}

			stack.Push (message);
		}

		/// <summary>
		/// Called when the beginning of a message is encountered in the stream.
		/// </summary>
		/// <remarks>
		/// <para>Called when the beginning of a message is encountered in the stream.</para>
		/// <para>This method is always paired with a corresponding call to <see cref="OnMimeMessageEndAsync"/> when the end of the message is found.</para>
		/// </remarks>
		/// <returns>An asynchronous task context.</returns>
		/// <param name="beginOffset">The offset into the stream where the message begins.</param>
		/// <param name="beginLineNumber">The line number where the message begins.</param>
		/// <param name="cancellationToken">The cancellation token.</param>
		protected virtual Task OnMimeMessageBeginAsync (long beginOffset, int beginLineNumber, CancellationToken cancellationToken)
		{
			OnMimeMessageBegin (beginOffset, beginLineNumber, cancellationToken);
			return Task.CompletedTask;
		}

		/// <summary>
		/// Called when the end of a message is encountered in the stream.
		/// </summary>
		/// <remarks>
		/// <para>Called when the end of a message is encountered in the stream.</para>
		/// <para>This method is always paired with a corresponding call to <see cref="OnMimeMessageBegin"/>.</para>
		/// </remarks>
		/// <param name="beginOffset">The offset into the stream where the message began.</param>
		/// <param name="beginLineNumber">The line number where the message began.</param>
		/// <param name="headersEndOffset">The offset into the stream where the message headers ended and the content began.</param>
		/// <param name="endOffset">The offset into the stream where the message ended.</param>
		/// <param name="lines">The length of the message as measured in lines.</param>
		/// <param name="cancellationToken">The cancellation token.</param>
		protected virtual void OnMimeMessageEnd (long beginOffset, int beginLineNumber, long headersEndOffset, long endOffset, int lines, CancellationToken cancellationToken)
		{
			if (stack.Count > 1)
				stack.Pop ();
		}

		/// <summary>
		/// Called when the end of a message is encountered in the stream.
		/// </summary>
		/// <remarks>
		/// <para>Called when the end of a message is encountered in the stream.</para>
		/// <para>This method is always paired with a corresponding call to <see cref="OnMimeMessageBeginAsync"/>.</para>
		/// </remarks>
		/// <returns>An asynchronous task context.</returns>
		/// <param name="beginOffset">The offset into the stream where the message began.</param>
		/// <param name="beginLineNumber">The line number where the message began.</param>
		/// <param name="headersEndOffset">The offset into the stream where the message headers ended and the content began.</param>
		/// <param name="endOffset">The offset into the stream where the message ended.</param>
		/// <param name="lines">The length of the message as measured in lines.</param>
		/// <param name="cancellationToken">The cancellation token.</param>
		protected virtual Task OnMimeMessageEndAsync (long beginOffset, int beginLineNumber, long headersEndOffset, long endOffset, int lines, CancellationToken cancellationToken)
		{
			OnMimeMessageEnd (beginOffset, beginLineNumber, headersEndOffset, endOffset, lines, cancellationToken);
			return Task.CompletedTask;
		}

		#endregion MimeMessage Events

		#region MimePart Events

		/// <summary>
		/// Called when the beginning of a MIME part is encountered in the stream.
		/// </summary>
		/// <remarks>
		/// <para>Called when the beginning of a MIME part is encountered in the stream.</para>
		/// <para>This method is always paired with a corresponding call to <see cref="OnMimePartEnd"/> when the end of the MIME part is found.</para>
		/// </remarks>
		/// <param name="contentType">The parsed <c>Content-Type</c> header of the MIME part.</param>
		/// <param name="beginOffset">The offset into the stream where the MIME part begins.</param>
		/// <param name="beginLineNumber">The line number where the MIME part begins.</param>
		/// <param name="cancellationToken">The cancellation token.</param>
		protected virtual void OnMimePartBegin (ContentType contentType, long beginOffset, int beginLineNumber, CancellationToken cancellationToken)
		{
			var toplevel = stack.Count > 0 && stack.Peek () is MimeMessage;
			var part = Options.CreateEntity (contentType, headers, hasBodySeparator, toplevel, depth);

			PushEntity (part);
		}

		/// <summary>
		/// Called when the beginning of a MIME part is encountered in the stream.
		/// </summary>
		/// <remarks>
		/// <para>Called when the beginning of a MIME part is encountered in the stream.</para>
		/// <para>This method is always paired with a corresponding call to <see cref="OnMimePartEndAsync"/> when the end of the MIME part is found.</para>
		/// </remarks>
		/// <returns>An asynchronous task context.</returns>
		/// <param name="contentType">The parsed <c>Content-Type</c> header of the MIME part.</param>
		/// <param name="beginOffset">The offset into the stream where the MIME part begins.</param>
		/// <param name="beginLineNumber">The line number where the MIME part begins.</param>
		/// <param name="cancellationToken">The cancellation token.</param>
		protected virtual Task OnMimePartBeginAsync (ContentType contentType, long beginOffset, int beginLineNumber, CancellationToken cancellationToken)
		{
			OnMimePartBegin (contentType, beginOffset, beginLineNumber, cancellationToken);
			return Task.CompletedTask;
		}

		/// <summary>
		/// Called when the beginning of a MIME part's content is encountered in the stream.
		/// </summary>
		/// <remarks>
		/// <para>Called when the beginning of a MIME part's content is encountered in the stream.</para>
		/// <para>This method is always paired with a corresponding call to <see cref="OnMimePartContentEnd"/>.</para>
		/// </remarks>
		/// <param name="beginOffset">The offset into the stream where the MIME part content began.</param>
		/// <param name="beginLineNumber">The line number where the MIME part content began.</param>
		/// <param name="cancellationToken">The cancellation token.</param>
		protected virtual void OnMimePartContentBegin (long beginOffset, int beginLineNumber, CancellationToken cancellationToken)
		{
			content = storage == MimeContentStorage.Source ? null : new MemoryBlockStream ();
		}

		/// <summary>
		/// Called when the beginning of a MIME part's content is encountered in the stream.
		/// </summary>
		/// <remarks>
		/// <para>Called when the beginning of a MIME part's content is encountered in the stream.</para>
		/// <para>This method is always paired with a corresponding call to <see cref="OnMimePartContentEndAsync"/>.</para>
		/// </remarks>
		/// <returns>An asynchronous task context.</returns>
		/// <param name="beginOffset">The offset into the stream where the MIME part content began.</param>
		/// <param name="beginLineNumber">The line number where the MIME part content began.</param>
		/// <param name="cancellationToken">The cancellation token.</param>
		protected virtual Task OnMimePartContentBeginAsync (long beginOffset, int beginLineNumber, CancellationToken cancellationToken)
		{
			OnMimePartContentBegin (beginOffset, beginLineNumber, cancellationToken);
			return Task.CompletedTask;
		}

		/// <summary>
		/// Called when MIME part content is read from the stream.
		/// </summary>
		/// <remarks>
		/// <para>Called when MIME part content is read from the stream.</para>
		/// </remarks>
		/// <param name="buffer">A buffer containing the MIME part content.</param>
		/// <param name="startIndex">The index denoting the starting position of the content within the buffer.</param>
		/// <param name="count">The length of the content within the buffer, in bytes.</param>
		/// <param name="cancellationToken">The cancellation token.</param>
		protected virtual void OnMimePartContentRead (byte[] buffer, int startIndex, int count, CancellationToken cancellationToken)
		{
			if (content is not null)
				content.Write (buffer, startIndex, count);
		}

		/// <summary>
		/// Called when MIME part content is read from the stream.
		/// </summary>
		/// <remarks>
		/// <para>Called when MIME part content is read from the stream.</para>
		/// <para>The newline sequence that precedes a multipart boundary marker is considered to be part of the
		/// boundary marker and is not included in the content passed to this method.</para>
		/// </remarks>
		/// <returns>An asynchronous task context.</returns>
		/// <param name="buffer">A buffer containing the MIME part content.</param>
		/// <param name="startIndex">The index denoting the starting position of the content within the buffer.</param>
		/// <param name="count">The length of the content within the buffer, in bytes.</param>
		/// <param name="cancellationToken">The cancellation token.</param>
		protected virtual Task OnMimePartContentReadAsync (byte[] buffer, int startIndex, int count, CancellationToken cancellationToken)
		{
			OnMimePartContentRead (buffer, startIndex, count, cancellationToken);
			return Task.CompletedTask;
		}

		/// <summary>
		/// Called when the end of a MIME part's content is encountered in the stream.
		/// </summary>
		/// <remarks>
		/// <para>Called when the end of a MIME part's content is encountered in the stream.</para>
		/// <para>This method is always paired with a corresponding call to <see cref="OnMimePartContentBegin"/>.</para>
		/// </remarks>
		/// <param name="beginOffset">The offset into the stream where the MIME part content began.</param>
		/// <param name="beginLineNumber">The line number where the MIME part content began.</param>
		/// <param name="endOffset">The offset into the stream where the MIME part content ended.</param>
		/// <param name="lines">The length of the MIME part content as measured in lines.</param>
		/// <param name="newLineFormat">The new-line format of the content, if known.</param>
		/// <param name="cancellationToken">The cancellation token.</param>
		protected virtual void OnMimePartContentEnd (long beginOffset, int beginLineNumber, long endOffset, int lines, NewLineFormat? newLineFormat, CancellationToken cancellationToken)
		{
			if (endOffset <= beginOffset && !newLineFormat.HasValue) {
				// Note: Leave the part's Content null when there is no body at all. This tells Multipart.WriteTo() that the part
				// ends with its header block, whose new-line sequence doubles as the new-line sequence that precedes the next
				// boundary marker (see MimeEntity.EndsWithDelimiterNewLine).
				content?.Dispose ();
				content = null;
				return;
			}

			var part = (MimePart) stack.Peek ();

			if (content is null /* Source storage */) {
				content = new BoundedStream (reader.stream, beginOffset, endOffset, true);
			} else {
				// Note: MimeReader only passes the bytes within [beginOffset, endOffset) to OnMimePartContentRead(), so this
				// is normally a no-op. It is kept as a cheap safeguard so that the content always matches the reported offsets.
				content.SetLength (endOffset - beginOffset);
				content.Position = 0;
			}

			part.Content = new MimeContent (content, part.ContentTransferEncoding) { NewLineFormat = newLineFormat };
			content = null;
		}

		/// <summary>
		/// Called when the end of a MIME part's content is encountered in the stream.
		/// </summary>
		/// <remarks>
		/// <para>Called when the end of a MIME part's content is encountered in the stream.</para>
		/// <para>This method is always paired with a corresponding call to <see cref="OnMimePartContentBeginAsync"/>.</para>
		/// </remarks>
		/// <returns>An asynchronous task context.</returns>
		/// <param name="beginOffset">The offset into the stream where the MIME part content began.</param>
		/// <param name="beginLineNumber">The line number where the MIME part content began.</param>
		/// <param name="endOffset">The offset into the stream where the MIME part content ended.</param>
		/// <param name="lines">The length of the MIME part content as measured in lines.</param>
		/// <param name="newLineFormat">The new-line format of the content, if known.</param>
		/// <param name="cancellationToken">The cancellation token.</param>
		protected virtual Task OnMimePartContentEndAsync (long beginOffset, int beginLineNumber, long endOffset, int lines, NewLineFormat? newLineFormat, CancellationToken cancellationToken)
		{
			OnMimePartContentEnd (beginOffset, beginLineNumber, endOffset, lines, newLineFormat, cancellationToken);
			return Task.CompletedTask;
		}

		/// <summary>
		/// Called when the end of a MIME part is encountered in the stream.
		/// </summary>
		/// <remarks>
		/// <para>Called when the end of a MIME part is encountered in the stream.</para>
		/// <para>This method is always paired with a corresponding call to <see cref="OnMimePartBegin"/>.</para>
		/// </remarks>
		/// <param name="contentType">The parsed <c>Content-Type</c> header of the MIME part.</param>
		/// <param name="beginOffset">The offset into the stream where the MIME part began.</param>
		/// <param name="beginLineNumber">The line number where the MIME part began.</param>
		/// <param name="headersEndOffset">The offset into the stream where the MIME part headers ended and the content began.</param>
		/// <param name="endOffset">The offset into the stream where the MIME part ends.</param>
		/// <param name="lines">The length of the MIME part as measured in lines.</param>
		/// <param name="cancellationToken">The cancellation token.</param>
		protected virtual void OnMimePartEnd (ContentType contentType, long beginOffset, int beginLineNumber, long headersEndOffset, long endOffset, int lines, CancellationToken cancellationToken)
		{
			PopEntity ();
		}

		/// <summary>
		/// Called when the end of a MIME part is encountered in the stream.
		/// </summary>
		/// <remarks>
		/// <para>Called when the end of a MIME part is encountered in the stream.</para>
		/// <para>This method is always paired with a corresponding call to <see cref="OnMimePartBeginAsync"/>.</para>
		/// </remarks>
		/// <returns>An asynchronous task context.</returns>
		/// <param name="contentType">The parsed <c>Content-Type</c> header of the MIME part.</param>
		/// <param name="beginOffset">The offset into the stream where the MIME part began.</param>
		/// <param name="beginLineNumber">The line number where the MIME part began.</param>
		/// <param name="headersEndOffset">The offset into the stream where the MIME part headers ended and the content began.</param>
		/// <param name="endOffset">The offset into the stream where the MIME part ends.</param>
		/// <param name="lines">The length of the MIME part as measured in lines.</param>
		/// <param name="cancellationToken">The cancellation token.</param>
		protected virtual Task OnMimePartEndAsync (ContentType contentType, long beginOffset, int beginLineNumber, long headersEndOffset, long endOffset, int lines, CancellationToken cancellationToken)
		{
			OnMimePartEnd (contentType, beginOffset, beginLineNumber, headersEndOffset, endOffset, lines, cancellationToken);
			return Task.CompletedTask;
		}

		#endregion MimePart Events

		#region MessagePart Events

		/// <summary>
		/// Called when the beginning of a message part is encountered in the stream.
		/// </summary>
		/// <remarks>
		/// <para>Called when the beginning of a message part is encountered in the stream.</para>
		/// <para>This method is always paired with a corresponding call to <see cref="OnMessagePartEnd"/> when the end of the message part is found.</para>
		/// </remarks>
		/// <param name="contentType">The parsed <c>Content-Type</c> header of the MIME part.</param>
		/// <param name="beginOffset">The offset into the stream where the message part begins.</param>
		/// <param name="beginLineNumber">The line number where the message part begins.</param>
		/// <param name="cancellationToken">The cancellation token.</param>
		protected virtual void OnMessagePartBegin (ContentType contentType, long beginOffset, int beginLineNumber, CancellationToken cancellationToken)
		{
			var toplevel = stack.Count > 0 && stack.Peek () is MimeMessage;
			var rfc822 = Options.CreateEntity (contentType, headers, hasBodySeparator, toplevel, depth);

			parsingMessageHeaders = true;
			PushEntity (rfc822);
			depth++;
		}

		/// <summary>
		/// Called when the beginning of a message part is encountered in the stream.
		/// </summary>
		/// <remarks>
		/// <para>Called when the beginning of a message part is encountered in the stream.</para>
		/// <para>This method is always paired with a corresponding call to <see cref="OnMessagePartEndAsync"/> when the end of the message part is found.</para>
		/// </remarks>
		/// <returns>An asynchronous task context.</returns>
		/// <param name="contentType">The parsed <c>Content-Type</c> header of the MIME part.</param>
		/// <param name="beginOffset">The offset into the stream where the message part begins.</param>
		/// <param name="beginLineNumber">The line number where the message part begins.</param>
		/// <param name="cancellationToken">The cancellation token.</param>
		protected virtual Task OnMessagePartBeginAsync (ContentType contentType, long beginOffset, int beginLineNumber, CancellationToken cancellationToken)
		{
			OnMessagePartBegin (contentType, beginOffset, beginLineNumber, cancellationToken);
			return Task.CompletedTask;
		}

		/// <summary>
		/// Called when the end of a message part is encountered in the stream.
		/// </summary>
		/// <remarks>
		/// <para>Called when the end of a message part is encountered in the stream.</para>
		/// <para>This method is always paired with a corresponding call to <see cref="OnMessagePartBegin"/>.</para>
		/// </remarks>
		/// <param name="contentType">The parsed <c>Content-Type</c> header of the MIME part.</param>
		/// <param name="beginOffset">The offset into the stream where the message part began.</param>
		/// <param name="beginLineNumber">The line number where the message part began.</param>
		/// <param name="headersEndOffset">The offset into the stream where the MIME part headers ended and the content began.</param>
		/// <param name="endOffset">The offset into the stream where the MIME part ends.</param>
		/// <param name="lines">The length of the MIME part as measured in lines.</param>
		/// <param name="cancellationToken">The cancellation token.</param>
		protected virtual void OnMessagePartEnd (ContentType contentType, long beginOffset, int beginLineNumber, long headersEndOffset, long endOffset, int lines, CancellationToken cancellationToken)
		{
			PopEntity ();
			depth--;
		}

		/// <summary>
		/// Called when the end of a message part is encountered in the stream.
		/// </summary>
		/// <remarks>
		/// <para>Called when the end of a message part is encountered in the stream.</para>
		/// <para>This method is always paired with a corresponding call to <see cref="OnMessagePartBeginAsync"/>.</para>
		/// </remarks>
		/// <returns>An asynchronous task context.</returns>
		/// <param name="contentType">The parsed <c>Content-Type</c> header of the MIME part.</param>
		/// <param name="beginOffset">The offset into the stream where the message part began.</param>
		/// <param name="beginLineNumber">The line number where the message part began.</param>
		/// <param name="headersEndOffset">The offset into the stream where the MIME part headers ended and the content began.</param>
		/// <param name="endOffset">The offset into the stream where the MIME part ends.</param>
		/// <param name="lines">The length of the MIME part as measured in lines.</param>
		/// <param name="cancellationToken">The cancellation token.</param>
		protected virtual Task OnMessagePartEndAsync (ContentType contentType, long beginOffset, int beginLineNumber, long headersEndOffset, long endOffset, int lines, CancellationToken cancellationToken)
		{
			OnMessagePartEnd (contentType, beginOffset, beginLineNumber, headersEndOffset, endOffset, lines, cancellationToken);
			return Task.CompletedTask;
		}

		#endregion MessagePart Events

		#region Multipart Events

		/// <summary>
		/// Called when the beginning of a multipart is encountered in the stream.
		/// </summary>
		/// <remarks>
		/// <para>Called when the beginning of a multipart is encountered in the stream.</para>
		/// <para>This method is always paired with a corresponding call to <see cref="OnMultipartEnd"/> when the end of the multipart is found.</para>
		/// </remarks>
		/// <param name="contentType">The parsed <c>Content-Type</c> header of the multipart.</param>
		/// <param name="beginOffset">The offset into the stream where the multipart begins.</param>
		/// <param name="beginLineNumber">The line number where the multipart begins.</param>
		/// <param name="cancellationToken">The cancellation token.</param>
		protected virtual void OnMultipartBegin (ContentType contentType, long beginOffset, int beginLineNumber, CancellationToken cancellationToken)
		{
			var toplevel = stack.Count > 0 && stack.Peek () is MimeMessage;
			var multipart = Options.CreateEntity (contentType, headers, hasBodySeparator, toplevel, depth);

			PushEntity (multipart);
			depth++;
		}

		/// <summary>
		/// Called when the beginning of a multipart is encountered in the stream.
		/// </summary>
		/// <remarks>
		/// <para>Called when the beginning of a multipart is encountered in the stream.</para>
		/// <para>This method is always paired with a corresponding call to <see cref="OnMultipartEndAsync"/> when the end of the multipart is found.</para>
		/// </remarks>
		/// <returns>An asynchronous task context.</returns>
		/// <param name="contentType">The parsed <c>Content-Type</c> header of the multipart.</param>
		/// <param name="beginOffset">The offset into the stream where the multipart begins.</param>
		/// <param name="beginLineNumber">The line number where the multipart begins.</param>
		/// <param name="cancellationToken">The cancellation token.</param>
		protected virtual Task OnMultipartBeginAsync (ContentType contentType, long beginOffset, int beginLineNumber, CancellationToken cancellationToken)
		{
			OnMultipartBegin (contentType, beginOffset, beginLineNumber, cancellationToken);
			return Task.CompletedTask;
		}

		/// <summary>
		/// Called when a multipart boundary is encountered in the stream.
		/// </summary>
		/// <remarks>
		/// Called when a multipart boundary is encountered in the stream.
		/// </remarks>
		/// <param name="beginOffset">The offset into the stream where the boundary marker began.</param>
		/// <param name="lineNumber">The line number where the boundary marker was found in the stream.</param>
		/// <param name="cancellationToken">The cancellation token.</param>
		protected virtual void OnMultipartBoundaryBegin (long beginOffset, int lineNumber, CancellationToken cancellationToken)
		{
		}

		/// <summary>
		/// Called when a multipart boundary is encountered in the stream.
		/// </summary>
		/// <remarks>
		/// Called when a multipart boundary is encountered in the stream.
		/// </remarks>
		/// <returns>An asynchronous task context.</returns>
		/// <param name="beginOffset">The offset into the stream where the boundary marker began.</param>
		/// <param name="lineNumber">The line number where the boundary marker was found in the stream.</param>
		/// <param name="cancellationToken">The cancellation token.</param>
		protected virtual Task OnMultipartBoundaryBeginAsync (long beginOffset, int lineNumber, CancellationToken cancellationToken)
		{
			OnMultipartBoundaryBegin (beginOffset, lineNumber, cancellationToken);
			return Task.CompletedTask;
		}

		/// <summary>
		/// Called when a multipart boundary is encountered in the stream.
		/// </summary>
		/// <remarks>
		/// Called when a multipart boundary is encountered in the stream.
		/// </remarks>
		/// <param name="buffer">The buffer containing the boundary marker.</param>
		/// <param name="startIndex">The index denoting the starting position of the boundary marker within the buffer.</param>
		/// <param name="count">The length of the boundary marker within the buffer, in bytes.</param>
		/// <param name="beginOffset">The offset into the stream where the boundary marker began.</param>
		/// <param name="lineNumber">The line number where the boundary marker exists within the stream.</param>
		/// <param name="cancellationToken">The cancellation token.</param>
		protected virtual void OnMultipartBoundaryRead (byte[] buffer, int startIndex, int count, long beginOffset, int lineNumber, CancellationToken cancellationToken)
		{
			// Note: Each call to OnMultipartBoundaryRead will contain a full boundary marker. If rawBoundary is *not* null,
			// then it means that we've encountered a "double boundary". In order to support this scenario, we append the
			// second (or third, etc) boundary to the existing rawBoundary buffer.
			int rawIndex;

			if (rawBoundary != null) {
				rawIndex = rawBoundary.Length;
				Array.Resize (ref rawBoundary, rawIndex + count);
			} else {
				rawBoundary = new byte[count];
				rawIndex = 0;
			}

			Buffer.BlockCopy (buffer, startIndex, rawBoundary, rawIndex, count);
		}

		/// <summary>
		/// Called when a multipart boundary is encountered in the stream.
		/// </summary>
		/// <remarks>
		/// Called when a multipart boundary is encountered in the stream.
		/// </remarks>
		/// <returns>An asynchronous task context.</returns>
		/// <param name="buffer">The buffer containing the boundary marker.</param>
		/// <param name="startIndex">The index denoting the starting position of the boundary marker within the buffer.</param>
		/// <param name="count">The length of the boundary marker within the buffer, in bytes.</param>
		/// <param name="beginOffset">The offset into the stream where the boundary marker began.</param>
		/// <param name="lineNumber">The line number where the boundary marker exists within the stream.</param>
		/// <param name="cancellationToken">The cancellation token.</param>
		protected virtual Task OnMultipartBoundaryReadAsync (byte[] buffer, int startIndex, int count, long beginOffset, int lineNumber, CancellationToken cancellationToken)
		{
			OnMultipartBoundaryRead (buffer, startIndex, count, beginOffset, lineNumber, cancellationToken);
			return Task.CompletedTask;
		}

		/// <summary>
		/// Called when a multipart boundary is encountered in the stream.
		/// </summary>
		/// <remarks>
		/// Called when a multipart boundary is encountered in the stream.
		/// </remarks>
		/// <param name="beginOffset">The offset into the stream where the boundary marker began.</param>
		/// <param name="lineNumber">The line number where the boundary marker was found in the stream.</param>
		/// <param name="endOffset">The offset into the stream where the boundary marker ended.</param>
		/// <param name="cancellationToken">The cancellation token.</param>
		protected virtual void OnMultipartBoundaryEnd (long beginOffset, int lineNumber, long endOffset, CancellationToken cancellationToken)
		{
		}

		/// <summary>
		/// Called when a multipart boundary is encountered in the stream.
		/// </summary>
		/// <remarks>
		/// Called when a multipart boundary is encountered in the stream.
		/// </remarks>
		/// <returns>An asynchronous task context.</returns>
		/// <param name="beginOffset">The offset into the stream where the boundary marker began.</param>
		/// <param name="lineNumber">The line number where the boundary marker was found in the stream.</param>
		/// <param name="endOffset">The offset into the stream where the boundary marker ended.</param>
		/// <param name="cancellationToken">The cancellation token.</param>
		protected virtual Task OnMultipartBoundaryEndAsync (long beginOffset, int lineNumber, long endOffset, CancellationToken cancellationToken)
		{
			OnMultipartBoundaryEnd (beginOffset, lineNumber, endOffset, cancellationToken);
			return Task.CompletedTask;
		}

		/// <summary>
		/// Called when a multipart end boundary is encountered in the stream.
		/// </summary>
		/// <remarks>
		/// Called when a multipart end boundary is encountered in the stream.
		/// </remarks>
		/// <param name="beginOffset">The offset into the stream where the boundary marker began.</param>
		/// <param name="lineNumber">The line number where the boundary marker was found in the stream.</param>
		/// <param name="cancellationToken">The cancellation token.</param>
		protected virtual void OnMultipartEndBoundaryBegin (long beginOffset, int lineNumber, CancellationToken cancellationToken)
		{
		}

		/// <summary>
		/// Called when a multipart end boundary is encountered in the stream.
		/// </summary>
		/// <remarks>
		/// Called when a multipart end boundary is encountered in the stream.
		/// </remarks>
		/// <returns>An asynchronous task context.</returns>
		/// <param name="beginOffset">The offset into the stream where the boundary marker began.</param>
		/// <param name="lineNumber">The line number where the boundary marker was found in the stream.</param>
		/// <param name="cancellationToken">The cancellation token.</param>
		protected virtual Task OnMultipartEndBoundaryBeginAsync (long beginOffset, int lineNumber, CancellationToken cancellationToken)
		{
			OnMultipartEndBoundaryBegin (beginOffset, lineNumber, cancellationToken);
			return Task.CompletedTask;
		}

		/// <summary>
		/// Called when a multipart end boundary is encountered in the stream.
		/// </summary>
		/// <remarks>
		/// Called when a multipart end boundary is encountered in the stream.
		/// </remarks>
		/// <param name="buffer">The buffer containing the boundary marker.</param>
		/// <param name="startIndex">The index denoting the starting position of the boundary marker within the buffer.</param>
		/// <param name="count">The length of the boundary marker within the buffer, in bytes.</param>
		/// <param name="beginOffset">The offset into the stream where the boundary marker began.</param>
		/// <param name="lineNumber">The line number where the boundary marker exists within the stream.</param>
		/// <param name="cancellationToken">The cancellation token.</param>
		protected virtual void OnMultipartEndBoundaryRead (byte[] buffer, int startIndex, int count, long beginOffset, int lineNumber, CancellationToken cancellationToken)
		{
			var multipart = (Multipart) stack.Peek ();
			var rawEndBoundary = new byte[count];

			Buffer.BlockCopy (buffer, startIndex, rawEndBoundary, 0, count);

			multipart.RawEndBoundary = rawEndBoundary;
		}

		/// <summary>
		/// Called when a multipart end boundary is encountered in the stream.
		/// </summary>
		/// <remarks>
		/// Called when a multipart end boundary is encountered in the stream.
		/// </remarks>
		/// <returns>An asynchronous task context.</returns>
		/// <param name="buffer">The buffer containing the boundary marker.</param>
		/// <param name="startIndex">The index denoting the starting position of the boundary marker within the buffer.</param>
		/// <param name="count">The length of the boundary marker within the buffer, in bytes.</param>
		/// <param name="beginOffset">The offset into the stream where the boundary marker began.</param>
		/// <param name="lineNumber">The line number where the boundary marker exists within the stream.</param>
		/// <param name="cancellationToken">The cancellation token.</param>
		protected virtual Task OnMultipartEndBoundaryReadAsync (byte[] buffer, int startIndex, int count, long beginOffset, int lineNumber, CancellationToken cancellationToken)
		{
			OnMultipartEndBoundaryRead (buffer, startIndex, count, beginOffset, lineNumber, cancellationToken);
			return Task.CompletedTask;
		}

		/// <summary>
		/// Called when a multipart end boundary is encountered in the stream.
		/// </summary>
		/// <remarks>
		/// Called when a multipart end boundary is encountered in the stream.
		/// </remarks>
		/// <param name="beginOffset">The offset into the stream where the boundary marker began.</param>
		/// <param name="lineNumber">The line number where the boundary marker was found in the stream.</param>
		/// <param name="endOffset">The offset into the stream where the boundary marker ended.</param>
		/// <param name="cancellationToken">The cancellation token.</param>
		protected virtual void OnMultipartEndBoundaryEnd (long beginOffset, int lineNumber, long endOffset, CancellationToken cancellationToken)
		{
		}

		/// <summary>
		/// Called when a multipart end boundary is encountered in the stream.
		/// </summary>
		/// <remarks>
		/// Called when a multipart end boundary is encountered in the stream.
		/// </remarks>
		/// <returns>An asynchronous task context.</returns>
		/// <param name="beginOffset">The offset into the stream where the boundary marker began.</param>
		/// <param name="lineNumber">The line number where the boundary marker was found in the stream.</param>
		/// <param name="endOffset">The offset into the stream where the boundary marker ended.</param>
		/// <param name="cancellationToken">The cancellation token.</param>
		protected virtual Task OnMultipartEndBoundaryEndAsync (long beginOffset, int lineNumber, long endOffset, CancellationToken cancellationToken)
		{
			OnMultipartEndBoundaryEnd (beginOffset, lineNumber, endOffset, cancellationToken);
			return Task.CompletedTask;
		}

		/// <summary>
		/// Called when the beginning of the preamble of a multipart is encountered in the stream.
		/// </summary>
		/// <remarks>
		/// <para>Called when the beginning of the preamble of a multipart is encountered in the stream.</para>
		/// <para>This method is always paired with a corresponding call to <see cref="OnMultipartPreambleEnd"/>.</para>
		/// </remarks>
		/// <param name="beginOffset">The offset into the stream where the preamble began.</param>
		/// <param name="beginLineNumber">The line number where the preamble began.</param>
		/// <param name="cancellationToken">The cancellation token.</param>
		protected virtual void OnMultipartPreambleBegin (long beginOffset, int beginLineNumber, CancellationToken cancellationToken)
		{
			content = new MemoryStream ();
		}

		/// <summary>
		/// Called when the beginning of the preamble of a multipart is encountered in the stream.
		/// </summary>
		/// <remarks>
		/// <para>Called when the beginning of the preamble of a multipart is encountered in the stream.</para>
		/// <para>This method is always paired with a corresponding call to <see cref="OnMultipartPreambleEndAsync"/>.</para>
		/// </remarks>
		/// <returns>An asynchronous task context.</returns>
		/// <param name="beginOffset">The offset into the stream where the preamble began.</param>
		/// <param name="beginLineNumber">The line number where the preamble began.</param>
		/// <param name="cancellationToken">The cancellation token.</param>
		protected virtual Task OnMultipartPreambleBeginAsync (long beginOffset, int beginLineNumber, CancellationToken cancellationToken)
		{
			OnMultipartPreambleBegin (beginOffset, beginLineNumber, cancellationToken);
			return Task.CompletedTask;
		}

		/// <summary>
		/// Called when multipart preamble text is read from the stream.
		/// </summary>
		/// <remarks>
		/// <para>Called when multipart preamble text is read from the stream.</para>
		/// </remarks>
		/// <param name="buffer">A buffer containing the multipart preamble text.</param>
		/// <param name="startIndex">The index denoting the starting position of the content within the buffer.</param>
		/// <param name="count">The length of the content within the buffer, in bytes.</param>
		/// <param name="cancellationToken">The cancellation token.</param>
		protected virtual void OnMultipartPreambleRead (byte[] buffer, int startIndex, int count, CancellationToken cancellationToken)
		{
			content!.Write (buffer, startIndex, count);
		}

		/// <summary>
		/// Called when multipart preamble text is read from the stream.
		/// </summary>
		/// <remarks>
		/// <para>Called when multipart preamble text is read from the stream.</para>
		/// </remarks>
		/// <returns>An asynchronous task context.</returns>
		/// <param name="buffer">A buffer containing the multipart preamble text.</param>
		/// <param name="startIndex">The index denoting the starting position of the content within the buffer.</param>
		/// <param name="count">The length of the content within the buffer, in bytes.</param>
		/// <param name="cancellationToken">The cancellation token.</param>
		protected virtual Task OnMultipartPreambleReadAsync (byte[] buffer, int startIndex, int count, CancellationToken cancellationToken)
		{
			OnMultipartPreambleRead (buffer, startIndex, count, cancellationToken);
			return Task.CompletedTask;
		}

		/// <summary>
		/// Called when the end of the preamble of a multipart is encountered in the stream.
		/// </summary>
		/// <remarks>
		/// <para>Called when the end of the preamble of a multipart is encountered in the stream.</para>
		/// <para>This method is always paired with a corresponding call to <see cref="OnMultipartPreambleBegin"/>.</para>
		/// </remarks>
		/// <param name="beginOffset">The offset into the stream where the multipart preamble began.</param>
		/// <param name="beginLineNumber">The line number where the multipart preamble began.</param>
		/// <param name="endOffset">The offset into the stream where the multipart preamble ended.</param>
		/// <param name="lines">The length of the multipart preamble as measured in lines.</param>
		/// <param name="cancellationToken">The cancellation token.</param>
		protected virtual void OnMultipartPreambleEnd (long beginOffset, int beginLineNumber, long endOffset, int lines, CancellationToken cancellationToken)
		{
			var multipart = (Multipart) stack.Peek ();

			// Note: MimeReader only passes the bytes within [beginOffset, endOffset) to OnMultipartPreambleRead(), so this
			// is normally a no-op. It is kept as a cheap safeguard so that the preamble always matches the reported offsets.
			content!.SetLength (endOffset - beginOffset);

			multipart.RawPreamble = ((MemoryStream) content).ToArray ();
			content.Dispose ();
			content = null;
		}

		/// <summary>
		/// Called when the end of the preamble of a multipart is encountered in the stream.
		/// </summary>
		/// <remarks>
		/// <para>Called when the end of the preamble of a multipart is encountered in the stream.</para>
		/// <para>This method is always paired with a corresponding call to <see cref="OnMultipartPreambleBeginAsync"/>.</para>
		/// </remarks>
		/// <returns>An asynchronous task context.</returns>
		/// <param name="beginOffset">The offset into the stream where the multipart preamble began.</param>
		/// <param name="beginLineNumber">The line number where the multipart preamble began.</param>
		/// <param name="endOffset">The offset into the stream where the multipart preamble ended.</param>
		/// <param name="lines">The length of the multipart preamble as measured in lines.</param>
		/// <param name="cancellationToken">The cancellation token.</param>
		protected virtual Task OnMultipartPreambleEndAsync (long beginOffset, int beginLineNumber, long endOffset, int lines, CancellationToken cancellationToken)
		{
			OnMultipartPreambleEnd (beginOffset, beginLineNumber, endOffset, lines, cancellationToken);
			return Task.CompletedTask;
		}

		/// <summary>
		/// Called when the beginning of the epilogue of a multipart is encountered in the stream.
		/// </summary>
		/// <remarks>
		/// <para>Called when the beginning of the epilogue of a multipart is encountered in the stream.</para>
		/// <para>This method is always paired with a corresponding call to <see cref="OnMultipartEpilogueEnd"/>.</para>
		/// </remarks>
		/// <param name="beginOffset">The offset into the stream where the epilogue began.</param>
		/// <param name="beginLineNumber">The line number where the epilogue began.</param>
		/// <param name="cancellationToken">The cancellation token.</param>
		protected virtual void OnMultipartEpilogueBegin (long beginOffset, int beginLineNumber, CancellationToken cancellationToken)
		{
			content = new MemoryStream ();
		}

		/// <summary>
		/// Called when the beginning of the epilogue of a multipart is encountered in the stream.
		/// </summary>
		/// <remarks>
		/// <para>Called when the beginning of the epilogue of a multipart is encountered in the stream.</para>
		/// <para>This method is always paired with a corresponding call to <see cref="OnMultipartEpilogueEndAsync"/>.</para>
		/// </remarks>
		/// <returns>An asynchronous task context.</returns>
		/// <param name="beginOffset">The offset into the stream where the epilogue began.</param>
		/// <param name="beginLineNumber">The line number where the epilogue began.</param>
		/// <param name="cancellationToken">The cancellation token.</param>
		protected virtual Task OnMultipartEpilogueBeginAsync (long beginOffset, int beginLineNumber, CancellationToken cancellationToken)
		{
			OnMultipartEpilogueBegin (beginOffset, beginLineNumber, cancellationToken);
			return Task.CompletedTask;
		}

		/// <summary>
		/// Called when multipart epilogue text is read from the stream.
		/// </summary>
		/// <remarks>
		/// <para>Called when multipart epilogue text is read from the stream.</para>
		/// </remarks>
		/// <param name="buffer">A buffer containing the multipart epilogue text.</param>
		/// <param name="startIndex">The index denoting the starting position of the content within the buffer.</param>
		/// <param name="count">The length of the content within the buffer, in bytes.</param>
		/// <param name="cancellationToken">The cancellation token.</param>
		protected virtual void OnMultipartEpilogueRead (byte[] buffer, int startIndex, int count, CancellationToken cancellationToken)
		{
			content!.Write (buffer, startIndex, count);
		}

		/// <summary>
		/// Called when multipart epilogue text is read from the stream.
		/// </summary>
		/// <remarks>
		/// <para>Called when multipart epilogue text is read from the stream.</para>
		/// <para>The newline sequence that precedes a multipart boundary marker is considered to be part of the
		/// boundary marker and is not included in the content passed to this method.</para>
		/// </remarks>
		/// <returns>An asynchronous task context.</returns>
		/// <param name="buffer">A buffer containing the multipart epilogue text.</param>
		/// <param name="startIndex">The index denoting the starting position of the content within the buffer.</param>
		/// <param name="count">The length of the content within the buffer, in bytes.</param>
		/// <param name="cancellationToken">The cancellation token.</param>
		protected virtual Task OnMultipartEpilogueReadAsync (byte[] buffer, int startIndex, int count, CancellationToken cancellationToken)
		{
			OnMultipartEpilogueRead (buffer, startIndex, count, cancellationToken);
			return Task.CompletedTask;
		}

		/// <summary>
		/// Called when the end of the epilogue of a multipart is encountered in the stream.
		/// </summary>
		/// <remarks>
		/// <para>Called when the end of the epilogue of a multipart is encountered in the stream.</para>
		/// <para>This method is always paired with a corresponding call to <see cref="OnMultipartEpilogueBegin"/>.</para>
		/// </remarks>
		/// <param name="beginOffset">The offset into the stream where the multipart epilogue began.</param>
		/// <param name="beginLineNumber">The line number where the multipart epilogue began.</param>
		/// <param name="endOffset">The offset into the stream where the multipart epilogue ended.</param>
		/// <param name="lines">The length of the multipart epilogue as measured in lines.</param>
		/// <param name="cancellationToken">The cancellation token.</param>
		protected virtual void OnMultipartEpilogueEnd (long beginOffset, int beginLineNumber, long endOffset, int lines, CancellationToken cancellationToken)
		{
			var multipart = (Multipart) stack.Peek ();

			// Note: MimeReader only passes the bytes within [beginOffset, endOffset) to OnMultipartEpilogueRead(), so this
			// is normally a no-op. It is kept as a cheap safeguard so that the epilogue always matches the reported offsets.
			content!.SetLength (endOffset - beginOffset);

			multipart.RawEpilogue = ((MemoryStream) content).ToArray ();
			content.Dispose ();
			content = null;
		}

		/// <summary>
		/// Called when the end of the epilogue of a multipart is encountered in the stream.
		/// </summary>
		/// <remarks>
		/// <para>Called when the end of the epilogue of a multipart is encountered in the stream.</para>
		/// <para>This method is always paired with a corresponding call to <see cref="OnMultipartEpilogueBeginAsync"/>.</para>
		/// </remarks>
		/// <returns>An asynchronous task context.</returns>
		/// <param name="beginOffset">The offset into the stream where the multipart epilogue began.</param>
		/// <param name="beginLineNumber">The line number where the multipart epilogue began.</param>
		/// <param name="endOffset">The offset into the stream where the multipart epilogue ended.</param>
		/// <param name="lines">The length of the multipart epilogue as measured in lines.</param>
		/// <param name="cancellationToken">The cancellation token.</param>
		protected virtual Task OnMultipartEpilogueEndAsync (long beginOffset, int beginLineNumber, long endOffset, int lines, CancellationToken cancellationToken)
		{
			OnMultipartEpilogueEnd (beginOffset, beginLineNumber, endOffset, lines, cancellationToken);
			return Task.CompletedTask;
		}

		/// <summary>
		/// Called when the end of a multipart is encountered in the stream.
		/// </summary>
		/// <remarks>
		/// <para>Called when the end of a multipart is encountered in the stream.</para>
		/// <para>This method is always paired with a corresponding call to <see cref="OnMultipartBegin"/>.</para>
		/// </remarks>
		/// <param name="contentType">The parsed <c>Content-Type</c> header of the multipart.</param>
		/// <param name="beginOffset">The offset into the stream where the multipart began.</param>
		/// <param name="beginLineNumber">The line number where the multipart began.</param>
		/// <param name="headersEndOffset">The offset into the stream where the multipart headers ended and the content began.</param>
		/// <param name="endOffset">The offset into the stream where the multipart ends.</param>
		/// <param name="lines">The length of the multipart as measured in lines.</param>
		/// <param name="cancellationToken">The cancellation token.</param>
		protected virtual void OnMultipartEnd (ContentType contentType, long beginOffset, int beginLineNumber, long headersEndOffset, long endOffset, int lines, CancellationToken cancellationToken)
		{
			var multipart = (Multipart) stack.Peek ();

			// If the multipart was truncated (no end boundary), preserve any boundary marker that was not followed by a MIME part.
			if (multipart.RawEndBoundary != null && multipart.RawEndBoundary.Length == 0)
				multipart.RawTrailingBoundary = rawBoundary;

			rawBoundary = null;

			PopEntity ();
			depth--;
		}

		/// <summary>
		/// Called when the end of a multipart is encountered in the stream.
		/// </summary>
		/// <remarks>
		/// <para>Called when the end of a multipart is encountered in the stream.</para>
		/// <para>This method is always paired with a corresponding call to <see cref="OnMultipartBegin"/>.</para>
		/// </remarks>
		/// <returns>An asynchronous task context.</returns>
		/// <param name="contentType">The parsed <c>Content-Type</c> header of the multipart.</param>
		/// <param name="beginOffset">The offset into the stream where the multipart began.</param>
		/// <param name="beginLineNumber">The line number where the multipart began.</param>
		/// <param name="headersEndOffset">The offset into the stream where the multipart headers ended and the content began.</param>
		/// <param name="endOffset">The offset into the stream where the multipart ends.</param>
		/// <param name="lines">The length of the multipart as measured in lines.</param>
		/// <param name="cancellationToken">The cancellation token.</param>
		protected virtual Task OnMultipartEndAsync (ContentType contentType, long beginOffset, int beginLineNumber, long headersEndOffset, long endOffset, int lines, CancellationToken cancellationToken)
		{
			OnMultipartEnd (contentType, beginOffset, beginLineNumber, headersEndOffset, endOffset, lines, cancellationToken);
			return Task.CompletedTask;
		}

		#endregion Multipart Events

		void Reset ()
		{
			while (stack.Count > 0) {
				var item = (IDisposable) stack.Pop ();
				item.Dispose ();
			}

			content?.Dispose ();
			content = null;
		}

		void Initialize (bool parsingMessageHeaders)
		{
			// Note: if a previously parsed MimePart's content has been read,
			// then the stream position will have moved and will need to be
			// reset.
			if (storage == MimeContentStorage.Source && reader.stream.Position != reader.position)
				reader.stream.Seek (reader.position, SeekOrigin.Begin);

			this.parsingMessageHeaders = parsingMessageHeaders;
			mboxMarkerOffset = -1;
			stack.Clear ();
			depth = 0;
		}

		/// <summary>
		/// Parse a single message/delivery-status status group from the stream.
		/// </summary>
		/// <remarks>
		/// Parses a single message/delivery-status status group from the stream.
		/// </remarks>
		/// <returns>The parsed status group or <see langword="null" /> if there are no more status
		/// groups to be found in the stream.</returns>
		/// <param name="cancellationToken">The cancellation token.</param>
		/// <exception cref="System.OperationCanceledException">
		/// The operation was canceled via the cancellation token.
		/// </exception>
		/// <exception cref="System.FormatException">
		/// There was an error parsing the status group.
		/// </exception>
		/// <exception cref="System.IO.IOException">
		/// An I/O error occurred.
		/// </exception>
		internal HeaderList? ParseStatusGroup (CancellationToken cancellationToken = default)
		{
			Initialize (false);

			try {
				// Note: Status groups are separated by 1 or more blank lines. If we run out of input
				// while skipping them, then there are no more status groups to parse.
				if (!reader.SkipBlankLines (cancellationToken))
					return null;

				reader.ReadHeaders (cancellationToken);
			} catch {
				Reset ();
				throw;
			}

			if (headers.Count == 0) {
				// Note: If we didn't parse any headers, then there was no status group. This can happen if
				// the remainder of the stream consists of nothing more than a stray byte or two (such as a
				// lone CR) that SkipBlankLines() could not consume.
				return null;
			}

			var parsed = new HeaderList (Options, headers.Count);
			foreach (var header in headers)
				parsed.Add (header);

			parsed.HasBodySeparator = hasBodySeparator;

			return parsed;
		}

		/// <summary>
		/// Parse a list of headers from the stream.
		/// </summary>
		/// <remarks>
		/// Parses a list of headers from the stream.
		/// </remarks>
		/// <returns>The parsed list of headers.</returns>
		/// <param name="cancellationToken">The cancellation token.</param>
		/// <exception cref="System.OperationCanceledException">
		/// The operation was canceled via the cancellation token.
		/// </exception>
		/// <exception cref="System.FormatException">
		/// There was an error parsing the headers.
		/// </exception>
		/// <exception cref="System.IO.IOException">
		/// An I/O error occurred.
		/// </exception>
		public HeaderList ParseHeaders (CancellationToken cancellationToken = default)
		{
			Initialize (false);

			try {
				reader.ReadHeaders (cancellationToken);
			} catch {
				Reset ();
				throw;
			}

			var parsed = new HeaderList (Options, headers.Count);
			foreach (var header in headers)
				parsed.Add (header);

			parsed.HasBodySeparator = hasBodySeparator;

			return parsed;
		}

		/// <summary>
		/// Asynchronously parse a list of headers from the stream.
		/// </summary>
		/// <remarks>
		/// Asynchronously parses a list of headers from the stream.
		/// </remarks>
		/// <returns>The parsed list of headers.</returns>
		/// <param name="cancellationToken">The cancellation token.</param>
		/// <exception cref="System.OperationCanceledException">
		/// The operation was canceled via the cancellation token.
		/// </exception>
		/// <exception cref="System.FormatException">
		/// There was an error parsing the headers.
		/// </exception>
		/// <exception cref="System.IO.IOException">
		/// An I/O error occurred.
		/// </exception>
		public async Task<HeaderList> ParseHeadersAsync (CancellationToken cancellationToken = default)
		{
			Initialize (false);

			try {
				await reader.ReadHeadersAsync (cancellationToken).ConfigureAwait (false);
			} catch {
				Reset ();
				throw;
			}

			var parsed = new HeaderList (Options, headers.Count);
			foreach (var header in headers)
				parsed.Add (header);

			parsed.HasBodySeparator = hasBodySeparator;

			return parsed;
		}

		/// <summary>
		/// Parse an entity from the stream.
		/// </summary>
		/// <remarks>
		/// Parses an entity from the stream.
		/// </remarks>
		/// <returns>The parsed entity.</returns>
		/// <param name="cancellationToken">The cancellation token.</param>
		/// <exception cref="System.OperationCanceledException">
		/// The operation was canceled via the cancellation token.
		/// </exception>
		/// <exception cref="System.FormatException">
		/// There was an error parsing the entity.
		/// </exception>
		/// <exception cref="System.IO.IOException">
		/// An I/O error occurred.
		/// </exception>
		public MimeEntity ParseEntity (CancellationToken cancellationToken = default)
		{
			Initialize (false);

			try {
				reader.ReadEntity (cancellationToken);
			} catch {
				Reset ();
				throw;
			}

			return (MimeEntity) stack.Pop ();
		}

		/// <summary>
		/// Asynchronously parse an entity from the stream.
		/// </summary>
		/// <remarks>
		/// Asynchronously parses an entity from the stream.
		/// </remarks>
		/// <returns>The parsed entity.</returns>
		/// <param name="cancellationToken">The cancellation token.</param>
		/// <exception cref="System.OperationCanceledException">
		/// The operation was canceled via the cancellation token.
		/// </exception>
		/// <exception cref="System.FormatException">
		/// There was an error parsing the entity.
		/// </exception>
		/// <exception cref="System.IO.IOException">
		/// An I/O error occurred.
		/// </exception>
		public async Task<MimeEntity> ParseEntityAsync (CancellationToken cancellationToken = default)
		{
			Initialize (false);

			try {
				await reader.ReadEntityAsync (cancellationToken).ConfigureAwait (false);
			} catch {
				Reset ();
				throw;
			}

			return (MimeEntity) stack.Pop ();
		}

		/// <summary>
		/// Parse a message from the stream.
		/// </summary>
		/// <remarks>
		/// Parses a message from the stream.
		/// </remarks>
		/// <returns>The parsed message.</returns>
		/// <param name="cancellationToken">The cancellation token.</param>
		/// <exception cref="System.OperationCanceledException">
		/// The operation was canceled via the cancellation token.
		/// </exception>
		/// <exception cref="System.FormatException">
		/// There was an error parsing the message.
		/// </exception>
		/// <exception cref="System.IO.IOException">
		/// An I/O error occurred.
		/// </exception>
		public MimeMessage ParseMessage (CancellationToken cancellationToken = default)
		{
			Initialize (true);

			try {
				reader.ReadMessage (cancellationToken);
			} catch {
				Reset ();
				throw;
			}

			return (MimeMessage) stack.Pop ();
		}

		/// <summary>
		/// Asynchronously parse a message from the stream.
		/// </summary>
		/// <remarks>
		/// Asynchronously parses a message from the stream.
		/// </remarks>
		/// <returns>The parsed message.</returns>
		/// <param name="cancellationToken">The cancellation token.</param>
		/// <exception cref="System.OperationCanceledException">
		/// The operation was canceled via the cancellation token.
		/// </exception>
		/// <exception cref="System.FormatException">
		/// There was an error parsing the message.
		/// </exception>
		/// <exception cref="System.IO.IOException">
		/// An I/O error occurred.
		/// </exception>
		public async Task<MimeMessage> ParseMessageAsync (CancellationToken cancellationToken = default)
		{
			Initialize (true);

			try {
				await reader.ReadMessageAsync (cancellationToken).ConfigureAwait (false);
			} catch {
				Reset ();
				throw;
			}

			return (MimeMessage) stack.Pop ();
		}

		internal Stream ReadToEos ()
		{
			return reader.ReadToEos ();
		}
	}
}
