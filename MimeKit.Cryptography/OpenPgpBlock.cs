//
// OpenPgpBlock.cs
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
using System.Threading;
using System.Threading.Tasks;
using System.Collections.Generic;

using Org.BouncyCastle.Bcpg;
using Org.BouncyCastle.Bcpg.OpenPgp;
using Org.BouncyCastle.Utilities.IO;

using MimeKit.IO;

namespace MimeKit.Cryptography {
	/// <summary>
	/// The kind of ASCII armor found in an inline OpenPGP block.
	/// </summary>
	/// <remarks>
	/// The beginning marker determines the kind of block. The marker alone does not
	/// establish whether the contents are encrypted or a signature is valid.
	/// </remarks>
	public enum OpenPgpBlockKind
	{
		/// <summary>
		/// Message armor, not necessarily encrypted.
		/// </summary>
		Message,

		/// <summary>
		/// A clear-signed message and its signature armor.
		/// </summary>
		SignedMessage,

		/// <summary>
		/// Public key armor.
		/// </summary>
		PublicKey,

		/// <summary>
		/// Private key armor.
		/// </summary>
		PrivateKey,

		/// <summary>
		/// A standalone signature with no implied signed content.
		/// </summary>
		Signature
	}

	/// <summary>
	/// The structural status of an inline OpenPGP block.
	/// </summary>
	/// <remarks>
	/// The status describes how the block ended. Even a complete block may contain
	/// malformed packets or an invalid signature.
	/// </remarks>
	public enum OpenPgpBlockStatus
	{
		/// <summary>
		/// All expected armor markers were found.
		/// </summary>
		Complete,

		/// <summary>
		/// The document ended before the expected marker.
		/// </summary>
		Truncated,

		/// <summary>
		/// Another block began before the expected marker.
		/// </summary>
		Interrupted,

		/// <summary>
		/// An unexpected end marker terminated the block.
		/// </summary>
		Malformed
	}

	/// <summary>
	/// The kind of message identified by the leading OpenPGP packets.
	/// </summary>
	/// <remarks>
	/// Unlike <see cref="OpenPgpBlockKind"/>, this classification is based on the
	/// packets inside the message armor rather than the armor label.
	/// </remarks>
	public enum OpenPgpMessageKind
	{
		/// <summary>
		/// An encrypted message, possibly also signed.
		/// </summary>
		Encrypted,

		/// <summary>
		/// A signed message whose signatures have not been verified.
		/// </summary>
		Signed,

		/// <summary>
		/// Other packet data, such as an unsigned literal.
		/// </summary>
		Other
	}

	/// <summary>
	/// Information obtained by inspecting the leading packets of an OpenPGP message.
	/// </summary>
	/// <remarks>
	/// Inspection does not look up keys, decrypt the message or verify signatures.
	/// </remarks>
	public sealed class OpenPgpMessageInfo
	{
		internal OpenPgpMessageInfo (OpenPgpMessageKind kind, List<long>? recipients = null)
		{
			Kind = kind;
			RecipientKeyIds = recipients == null ? Array.Empty<long> () : recipients.AsReadOnly ();
		}

		/// <summary>
		/// Get the kind of OpenPGP message.
		/// </summary>
		/// <remarks>
		/// An encrypted message may contain signatures that are not visible until decryption.
		/// </remarks>
		/// <value>The kind of message indicated by the leading packets.</value>
		public OpenPgpMessageKind Kind {
			get;
		}

		/// <summary>
		/// Get the available recipient key identifiers.
		/// </summary>
		/// <remarks>
		/// Hidden recipients are omitted. The list may be empty even if the message is encrypted.
		/// </remarks>
		/// <value>A read-only list of recipient key identifiers.</value>
		public IReadOnlyList<long> RecipientKeyIds {
			get;
		}
	}

	/// <summary>
	/// An inline OpenPGP block in a transfer-decoded document.
	/// </summary>
	/// <remarks>
	/// The block describes a range of bytes in its <see cref="OpenPgpDocument"/>.
	/// Keep the document open to read or process the block. Verification and decryption
	/// apply only to the block's payload, not to neighboring blocks or surrounding text.
	/// </remarks>
	public sealed class OpenPgpBlock
	{
		readonly OpenPgpDocument document;
		readonly long signatureStart;

		internal OpenPgpBlock (OpenPgpDocument document, OpenPgpBlockKind kind, OpenPgpBlockStatus status, long offset, long length, long signatureStart)
		{
			this.document = document;
			this.signatureStart = signatureStart;
			Kind = kind;
			Status = status;
			Offset = offset;
			Length = length;
		}

		/// <summary>
		/// Get the kind of OpenPGP block.
		/// </summary>
		/// <remarks>
		/// For <see cref="OpenPgpBlockKind.Message"/> armor, use <see cref="InspectMessage"/>
		/// to distinguish encrypted messages from opaque signed messages.
		/// </remarks>
		/// <value>The kind of block indicated by the beginning marker.</value>
		public OpenPgpBlockKind Kind {
			get;
		}

		/// <summary>
		/// Get the structural status of the block.
		/// </summary>
		/// <remarks>
		/// Only complete blocks can be processed. The status does not indicate whether
		/// a signature is valid.
		/// </remarks>
		/// <value>The status of the block's armor.</value>
		public OpenPgpBlockStatus Status {
			get;
		}

		/// <summary>
		/// Get the starting offset of the block.
		/// </summary>
		/// <remarks>
		/// The offset identifies the first byte of the beginning marker relative to
		/// the start of the decoded document.
		/// </remarks>
		/// <value>The zero-based byte offset.</value>
		public long Offset {
			get;
		}

		/// <summary>
		/// Get the length of the block.
		/// </summary>
		/// <remarks>
		/// The length includes the armor markers and the final marker's line ending,
		/// if present. An interrupted block ends just before the next beginning marker.
		/// </remarks>
		/// <value>The number of decoded bytes in the block.</value>
		public long Length {
			get;
		}

		/// <summary>
		/// Open a read-only stream over the original block.
		/// </summary>
		/// <remarks>
		/// The stream includes the armor markers and preserves malformed or incomplete
		/// content. It has an independent position and remains readable after the
		/// document is disposed.
		/// </remarks>
		/// <returns>A seekable stream positioned at the beginning of the block.</returns>
		/// <exception cref="System.InvalidOperationException">
		/// The scan did not retain a snapshot.
		/// </exception>
		/// <exception cref="System.ObjectDisposedException">
		/// The document has been disposed.
		/// </exception>
		public Stream OpenRead ()
		{
			return document.OpenRead (Offset, Length);
		}

		Stream OpenMessage (bool allowCleartext, CancellationToken cancellationToken)
		{
			document.CheckSnapshot ();

			cancellationToken.ThrowIfCancellationRequested ();

			if (Status != OpenPgpBlockStatus.Complete || !(Kind == OpenPgpBlockKind.Message || (allowCleartext && Kind == OpenPgpBlockKind.SignedMessage)))
				throw new InvalidOperationException ("This operation requires a complete OpenPGP message.");

			return new BufferedStream (OpenRead ());
		}

		static PgpObject ReadFirst (PgpObjectFactory factory)
		{
			var packet = factory.NextPgpObject ();

			if (packet is PgpMarker)
				packet = factory.NextPgpObject ();

			return packet ?? throw new FormatException ("Missing OpenPGP packet.");
		}

		Stream? Expand (PgpObject packet)
		{
			if (packet is not PgpCompressedData compressed)
				return null;

			// Bound the entire packet stream as well as the literal payload. Allow
			// space for packet headers and signatures even for a tiny output limit.
			const int overhead = 64 * 1024;
			long limit = Math.Min (document.MaxOutputBytes, long.MaxValue - overhead) + overhead;

			return compressed.GetDataStream (limit);
		}

		static PgpObject ReadExpanded (PgpObjectFactory factory)
		{
			var packet = ReadFirst (factory);

			if (packet is PgpCompressedData)
				throw new NotSupportedException ("Nested OpenPGP compression is not supported.");

			return packet;
		}

		/// <summary>
		/// Inspect the leading packets of an OpenPGP message.
		/// </summary>
		/// <remarks>
		/// Inspection does not require any keys. It does not validate the rest of the
		/// message, decrypt the content or verify signatures.
		/// </remarks>
		/// <param name="cancellationToken">The cancellation token.</param>
		/// <returns>The observed packet kind and available recipient IDs.</returns>
		/// <exception cref="System.InvalidOperationException">
		/// The block is not a complete <see cref="OpenPgpBlockKind.Message"/> or the scan did not retain a snapshot.
		/// </exception>
		/// <exception cref="System.ObjectDisposedException">
		/// The document has been disposed.
		/// </exception>
		/// <exception cref="System.FormatException">
		/// The armor is malformed or contains no packets.
		/// </exception>
		/// <exception cref="System.NotSupportedException">
		/// The message uses nested compression.
		/// </exception>
		/// <exception cref="System.IO.InvalidDataException">
		/// The expanded packet stream exceeds the configured limit.
		/// </exception>
		/// <exception cref="System.OperationCanceledException">
		/// The operation was canceled via the cancellation token.
		/// </exception>
		public OpenPgpMessageInfo InspectMessage (CancellationToken cancellationToken = default)
		{
			using var input = OpenMessage (false, cancellationToken);

			try {
				using var armor = new ArmoredInputStream (input);
				var factory = new PgpObjectFactory (armor);
				var packet = ReadFirst (factory);
				using var expanded = Expand (packet);

				if (expanded != null)
					packet = ReadExpanded (new PgpObjectFactory (expanded));

				cancellationToken.ThrowIfCancellationRequested ();

				if (packet is PgpEncryptedDataList encrypted) {
					var recipients = new List<long> ();

					foreach (var data in encrypted.GetEncryptedDataObjects ()) {
						if (data is PgpPublicKeyEncryptedData key && key.KeyId != 0)
							recipients.Add (key.KeyId);
					}

					return new OpenPgpMessageInfo (OpenPgpMessageKind.Encrypted, recipients);
				}

				if (packet is PgpOnePassSignatureList or PgpSignatureList)
					return new OpenPgpMessageInfo (OpenPgpMessageKind.Signed);

				return new OpenPgpMessageInfo (OpenPgpMessageKind.Other);
			} catch (ArmoredInputException ex) {
				throw new FormatException ("Invalid OpenPGP armor.", ex);
			} catch (StreamOverflowException ex) {
				throw new InvalidDataException ("The expanded OpenPGP packet stream is too large.", ex);
			}
		}

		/// <summary>
		/// Asynchronously inspect the leading packets of an OpenPGP message.
		/// </summary>
		/// <remarks>
		/// Inspection does not require any keys. It does not validate the rest of the
		/// message, decrypt the content or verify signatures.
		/// </remarks>
		/// <param name="cancellationToken">The cancellation token.</param>
		/// <returns>The observed packet kind and available recipient IDs.</returns>
		/// <exception cref="System.InvalidOperationException">
		/// The block is not a complete <see cref="OpenPgpBlockKind.Message"/> or the scan did not retain a snapshot.
		/// </exception>
		/// <exception cref="System.ObjectDisposedException">
		/// The document has been disposed.
		/// </exception>
		/// <exception cref="System.FormatException">
		/// The armor is malformed or contains no packets.
		/// </exception>
		/// <exception cref="System.NotSupportedException">
		/// The message uses nested compression.
		/// </exception>
		/// <exception cref="System.IO.InvalidDataException">
		/// The expanded packet stream exceeds the configured limit.
		/// </exception>
		/// <exception cref="System.OperationCanceledException">
		/// The operation was canceled via the cancellation token.
		/// </exception>
		public Task<OpenPgpMessageInfo> InspectMessageAsync (CancellationToken cancellationToken = default)
		{
			// Bouncy Castle's packet reader is synchronous, including decompression.
			return Task.Run (() => InspectMessage (cancellationToken), cancellationToken);
		}

		static InvalidDataException OutputLimitExceeded ()
		{
			return new InvalidDataException ("The OpenPGP payload exceeds MaxOutputBytes.");
		}

		static void SkipHeaders (Stream input, long end, CancellationToken cancellationToken)
		{
			ReadOnlySpan<byte> hash = "Hash: "u8;
			bool first = true;
			long pos = 0;

			while (pos < end) {
				long length = 0;

				while (pos < end) {
					if ((pos++ & 4095) == 0)
						cancellationToken.ThrowIfCancellationRequested ();

					int c = input.ReadByte ();
					if (c == '\r' && pos < end) {
						pos++;
						c = input.ReadByte ();

						if (c != '\n')
							throw new FormatException ("Invalid cleartext header line ending.");
					}

					if (c == '\n')
						break;

					if (c < 32 || c > 126 || (!first && length < hash.Length && c != hash[(int) length]))
						throw new FormatException ("Invalid cleartext signature header.");

					length++;
				}

				if (length == 0)
					return;

				if (!first && length <= hash.Length)
					throw new FormatException ("Invalid cleartext signature header.");

				first = false;
			}

			throw new FormatException ("Missing cleartext header separator.");
		}

		void ReadCleartext (Stream input, Stream writer, CancellationToken cancellationToken)
		{
			long end = signatureStart - Offset;

			SkipHeaders (input, end, cancellationToken);

			long written = 0, trimmed = 0;
			bool lineStart = true;

			// The last line ending belongs to the signature delimiter, not the signed text.
			for (long pos = input.Position; pos < end; pos++) {
				if ((pos & 4095) == 0)
					cancellationToken.ThrowIfCancellationRequested ();

				int c = input.ReadByte ();
				if (lineStart && c == '-') {
					if (++pos >= end || input.ReadByte () != ' ')
						throw new FormatException ("Invalid cleartext dash escape.");

					lineStart = false;
					continue;
				}

				if (c == '\r') {
					if (++pos >= end || input.ReadByte () != '\n')
						throw new FormatException ("Invalid cleartext line ending.");

					c = '\n';
				}

				if (c == '\n') {
					if (written > trimmed) {
						writer.SetLength (trimmed);
						writer.Position = written = trimmed;
					}

					if (pos + 1 < end) {
						if (document.MaxOutputBytes - written < 2)
							throw OutputLimitExceeded ();

						writer.WriteByte (13);
						writer.WriteByte (10);
						written += 2;
						trimmed = written;
					}

					lineStart = true;
					continue;
				}

				if (written < document.MaxOutputBytes)
					writer.WriteByte ((byte) c);

				written++;

				if (c != ' ' && c != '\t') {
					if (written > document.MaxOutputBytes)
						throw OutputLimitExceeded ();

					trimmed = written;
				}

				lineStart = false;
			}
		}

		static void CheckSignatures (PgpSignatureList signatures, bool cleartext, PgpOnePassSignatureList? onePass)
		{
			if (signatures.Count == 0 || (onePass != null && onePass.Count != signatures.Count))
				throw new FormatException ("Missing or mismatched OpenPGP signatures.");

			for (int i = 0; i < signatures.Count; i++) {
				var signature = signatures[i];

				if (signature.SignatureType != PgpSignature.CanonicalTextDocument && (cleartext || signature.SignatureType != PgpSignature.BinaryDocument))
					throw new FormatException ("Unexpected OpenPGP document signature type.");

				if (onePass != null) {
					var header = onePass[onePass.Count - i - 1];

					if (header.SignatureType != signature.SignatureType || header.HashAlgorithm != signature.HashAlgorithm ||
						header.KeyAlgorithm != signature.KeyAlgorithm || (signature.KeyId != 0 && header.KeyId != signature.KeyId))
						throw new FormatException ("Mismatched OpenPGP one-pass signature.");
				}
			}
		}

		PgpSignatureList? ReadLiteral (PgpObjectFactory factory, PgpObject packet, Stream payload, bool requireSigned, CancellationToken cancellationToken)
		{
			var outer = factory;
			using var expanded = Expand (packet);

			if (expanded != null) {
				factory = new PgpObjectFactory (expanded);
				packet = ReadExpanded (factory);
			}

			var onePass = packet as PgpOnePassSignatureList;
			var signatures = packet as PgpSignatureList;

			if (onePass != null || signatures != null)
				packet = factory.NextPgpObject ();
			else if (requireSigned)
				throw new InvalidOperationException ("Expected an opaque signed OpenPGP message.");

			if (packet is not PgpLiteralData literal)
				throw new FormatException ("Expected an OpenPGP literal data packet.");

			var stream = literal.GetDataStream ();
			var buffer = new byte[4096];

			try {
				int n;

				while ((n = stream.Read (buffer, 0, buffer.Length)) > 0) {
					cancellationToken.ThrowIfCancellationRequested ();

					if (n > document.MaxOutputBytes - payload.Length)
						throw OutputLimitExceeded ();

					payload.Write (buffer, 0, n);
				}
			} finally {
				Array.Clear (buffer, 0, buffer.Length);
			}

			var next = factory.NextPgpObject ();

			if (onePass != null) {
				signatures = next as PgpSignatureList ?? throw new FormatException ("Missing final OpenPGP signatures.");
				next = factory.NextPgpObject ();
			}

			if (next != null || (expanded != null && outer.NextPgpObject () != null))
				throw new FormatException ("Unexpected trailing OpenPGP packet.");

			if (signatures != null)
				CheckSignatures (signatures, false, onePass);

			return signatures;
		}

		PgpSignatureList ReadSignedMessage (Stream input, Stream payload, CancellationToken cancellationToken)
		{
			if (Kind == OpenPgpBlockKind.SignedMessage)
				ReadCleartext (input, payload, cancellationToken);

			using var armor = new ArmoredInputStream (input);
			var factory = new PgpObjectFactory (armor);
			var packet = ReadFirst (factory);

			if (Kind == OpenPgpBlockKind.SignedMessage) {
				if (packet is not PgpSignatureList signatures || factory.NextPgpObject () != null)
					throw new FormatException ("Expected a cleartext OpenPGP signature.");

				CheckSignatures (signatures, true, null);

				return signatures;
			}

			return ReadLiteral (factory, packet, payload, true, cancellationToken) ??
				throw new FormatException ("Missing OpenPGP signatures.");
		}

		PgpSignatureList? ReadDecryptedMessage (PgpObjectFactory factory, OpenPgpContext.DecryptedPacket decrypted, Stream payload, CancellationToken cancellationToken)
		{
			using (decrypted.Plaintext) {
				var inner = new PgpObjectFactory (decrypted.Plaintext);
				var result = ReadLiteral (inner, ReadFirst (inner), payload, false, cancellationToken);

				cancellationToken.ThrowIfCancellationRequested ();

				OpenPgpContext.CheckIntegrity (decrypted.Encrypted);

				if (factory.NextPgpObject () != null)
					throw new FormatException ("Unexpected packet after encrypted OpenPGP data.");

				return result;
			}
		}

		PgpSignatureList? ReadEncryptedMessage (OpenPgpContext context, Stream input, Stream payload, CancellationToken cancellationToken)
		{
			using var armor = new ArmoredInputStream (input);
			var factory = new PgpObjectFactory (armor);

			if (ReadFirst (factory) is not PgpEncryptedDataList encrypted)
				throw new InvalidOperationException ("Expected an encrypted OpenPGP message.");

			var decrypted = context.OpenEncryptedData (encrypted, cancellationToken);

			return ReadDecryptedMessage (factory, decrypted, payload, cancellationToken);
		}

		async Task<PgpSignatureList?> ReadEncryptedMessageAsync (OpenPgpContext context, Stream input, Stream payload, CancellationToken cancellationToken)
		{
			using var armor = new ArmoredInputStream (input);
			var factory = new PgpObjectFactory (armor);

			if (ReadFirst (factory) is not PgpEncryptedDataList encrypted)
				throw new InvalidOperationException ("Expected an encrypted OpenPGP message.");

			var decrypted = await context.OpenEncryptedDataAsync (encrypted, cancellationToken).ConfigureAwait (false);

			return ReadDecryptedMessage (factory, decrypted, payload, cancellationToken);
		}

		static void ValidateArguments (OpenPgpContext context, Stream output)
		{
			if (context == null)
				throw new ArgumentNullException (nameof (context));

			if (output == null)
				throw new ArgumentNullException (nameof (output));

			if (!output.CanWrite)
				throw new ArgumentException ("The output stream must be writable.", nameof (output));
		}

		DigitalSignatureCollection? Process (OpenPgpContext context, Stream output, bool decrypt, CancellationToken cancellationToken)
		{
			ValidateArguments (context, output);

			using var input = OpenMessage (!decrypt, cancellationToken);
			using Stream payload = Kind == OpenPgpBlockKind.SignedMessage ? new BufferedStream (new MemoryBlockStream ()) : new MemoryBlockStream ();
			PgpSignatureList? packets;

			try {
				if (decrypt)
					packets = ReadEncryptedMessage (context, input, payload, cancellationToken);
				else
					packets = ReadSignedMessage (input, payload, cancellationToken);
			} catch (ArmoredInputException ex) {
				throw new FormatException ("Invalid OpenPGP armor.", ex);
			} catch (StreamOverflowException ex) {
				throw new InvalidDataException ("The expanded OpenPGP packet stream is too large.", ex);
			}

			DigitalSignatureCollection? signatures = null;

			if (packets != null) {
				payload.Position = 0;
				signatures = context.GetDigitalSignatures (packets, payload, cancellationToken);
			}

			payload.Position = 0;

			var buffer = new byte[4096];

			try {
				int n;

				while ((n = payload.Read (buffer, 0, buffer.Length)) > 0) {
					cancellationToken.ThrowIfCancellationRequested ();

					if (output is ICancellableStream cancellable)
						cancellable.Write (buffer, 0, n, cancellationToken);
					else
						output.Write (buffer, 0, n);
				}

				cancellationToken.ThrowIfCancellationRequested ();
			} finally {
				Array.Clear (buffer, 0, buffer.Length);
			}

			return signatures;
		}

		async Task<DigitalSignatureCollection?> ProcessAsync (OpenPgpContext context, Stream output, bool decrypt, CancellationToken cancellationToken)
		{
			ValidateArguments (context, output);

			using var input = OpenMessage (!decrypt, cancellationToken);
			using Stream payload = Kind == OpenPgpBlockKind.SignedMessage ? new BufferedStream (new MemoryBlockStream ()) : new MemoryBlockStream ();
			PgpSignatureList? packets;

			try {
				// The packet reader and inflaters have no asynchronous API.
				if (decrypt)
					packets = await Task.Run (() => ReadEncryptedMessageAsync (context, input, payload, cancellationToken), cancellationToken).ConfigureAwait (false);
				else
					packets = await Task.Run (() => ReadSignedMessage (input, payload, cancellationToken), cancellationToken).ConfigureAwait (false);
			} catch (ArmoredInputException ex) {
				throw new FormatException ("Invalid OpenPGP armor.", ex);
			} catch (StreamOverflowException ex) {
				throw new InvalidDataException ("The expanded OpenPGP packet stream is too large.", ex);
			}

			DigitalSignatureCollection? signatures = null;

			if (packets != null) {
				payload.Position = 0;
				signatures = await context.GetDigitalSignaturesAsync (packets, payload, cancellationToken).ConfigureAwait (false);
			}

			payload.Position = 0;

			var buffer = new byte[4096];

			try {
				int n;

				while ((n = payload.Read (buffer, 0, buffer.Length)) > 0) {
					cancellationToken.ThrowIfCancellationRequested ();

					await output.WriteAsync (buffer, 0, n, cancellationToken).ConfigureAwait (false);
				}

				cancellationToken.ThrowIfCancellationRequested ();
			} finally {
				Array.Clear (buffer, 0, buffer.Length);
			}

			return signatures;
		}

		/// <summary>
		/// Extract a signed payload and prepare its signatures for verification.
		/// </summary>
		/// <remarks>
		/// <para>For clear-signed messages, this method removes dash escaping and trailing spaces
		/// and tabs from each line, normalizes line endings to CRLF and excludes the line ending
		/// immediately before the signature. For opaque signed messages, it preserves the literal bytes.</para>
		/// <para>Call <see cref="IDigitalSignature.Verify()"/> on each result. Extraction alone
		/// does not establish validity. Discard partial output on failure or cancellation.</para>
		/// </remarks>
		/// <param name="context">The caller's OpenPGP context and key retrieval policy.</param>
		/// <param name="output">A writable stream that remains open.</param>
		/// <param name="cancellationToken">The cancellation token.</param>
		/// <returns>All signatures for this payload only, including those with unknown keys.</returns>
		/// <exception cref="System.ArgumentNullException">
		/// <paramref name="context"/> or <paramref name="output"/> is <see langword="null"/>.
		/// </exception>
		/// <exception cref="System.ArgumentException">
		/// <paramref name="output"/> is not writable.
		/// </exception>
		/// <exception cref="System.InvalidOperationException">
		/// The block is not a complete signed message or the scan did not retain a snapshot.
		/// </exception>
		/// <exception cref="System.ObjectDisposedException">
		/// The document has been disposed.
		/// </exception>
		/// <exception cref="System.FormatException">
		/// The message or its signature packets are malformed.
		/// </exception>
		/// <exception cref="System.NotSupportedException">
		/// The message uses nested compression.
		/// </exception>
		/// <exception cref="System.IO.InvalidDataException">
		/// The payload or expanded packet stream exceeds the configured limit.
		/// </exception>
		/// <exception cref="System.IO.IOException">
		/// An I/O error occurred.
		/// </exception>
		/// <exception cref="System.OperationCanceledException">
		/// The operation was canceled via the cancellation token.
		/// </exception>
		public DigitalSignatureCollection VerifyTo (OpenPgpContext context, Stream output, CancellationToken cancellationToken = default)
		{
			return Process (context, output, false, cancellationToken)!;
		}

		/// <summary>
		/// Asynchronously extract a signed payload and prepare its signatures for verification.
		/// </summary>
		/// <remarks>
		/// <para>For clear-signed messages, this method removes dash escaping and trailing spaces
		/// and tabs from each line, normalizes line endings to CRLF and excludes the line ending
		/// immediately before the signature. For opaque signed messages, it preserves the literal bytes.</para>
		/// <para>Call <see cref="IDigitalSignature.Verify()"/> on each result. Extraction alone
		/// does not establish validity. Discard partial output on failure or cancellation.</para>
		/// </remarks>
		/// <param name="context">The caller's OpenPGP context and key retrieval policy.</param>
		/// <param name="output">A writable stream that remains open.</param>
		/// <param name="cancellationToken">The cancellation token.</param>
		/// <returns>All signatures for this payload only, including those with unknown keys.</returns>
		/// <exception cref="System.ArgumentNullException">
		/// <paramref name="context"/> or <paramref name="output"/> is <see langword="null"/>.
		/// </exception>
		/// <exception cref="System.ArgumentException">
		/// <paramref name="output"/> is not writable.
		/// </exception>
		/// <exception cref="System.InvalidOperationException">
		/// The block is not a complete signed message or the scan did not retain a snapshot.
		/// </exception>
		/// <exception cref="System.ObjectDisposedException">
		/// The document has been disposed.
		/// </exception>
		/// <exception cref="System.FormatException">
		/// The message or its signature packets are malformed.
		/// </exception>
		/// <exception cref="System.NotSupportedException">
		/// The message uses nested compression.
		/// </exception>
		/// <exception cref="System.IO.InvalidDataException">
		/// The payload or expanded packet stream exceeds the configured limit.
		/// </exception>
		/// <exception cref="System.IO.IOException">
		/// An I/O error occurred.
		/// </exception>
		/// <exception cref="System.OperationCanceledException">
		/// The operation was canceled via the cancellation token.
		/// </exception>
		public async Task<DigitalSignatureCollection> VerifyToAsync (OpenPgpContext context, Stream output, CancellationToken cancellationToken = default)
		{
			return (await ProcessAsync (context, output, false, cancellationToken).ConfigureAwait (false))!;
		}

		/// <summary>
		/// Decrypt an OpenPGP message and write its literal bytes to the output stream.
		/// </summary>
		/// <remarks>
		/// <para>The context's integrity requirements apply. Do not display the output before
		/// successful completion. Discard partial output on failure or cancellation and verify
		/// each returned signature separately.</para>
		/// <para>This method does not parse the payload as MIME, recursively process it or
		/// write plaintext to temporary files.</para>
		/// </remarks>
		/// <param name="context">The caller's OpenPGP context and key retrieval policy.</param>
		/// <param name="output">A writable stream that remains open.</param>
		/// <param name="cancellationToken">The cancellation token.</param>
		/// <returns>The embedded signatures, or <see langword="null"/> for an unsigned payload.</returns>
		/// <exception cref="System.ArgumentNullException">
		/// <paramref name="context"/> or <paramref name="output"/> is <see langword="null"/>.
		/// </exception>
		/// <exception cref="System.ArgumentException">
		/// <paramref name="output"/> is not writable.
		/// </exception>
		/// <exception cref="System.InvalidOperationException">
		/// The block is not a complete encrypted message or the scan did not retain a snapshot.
		/// </exception>
		/// <exception cref="System.ObjectDisposedException">
		/// The document has been disposed.
		/// </exception>
		/// <exception cref="System.FormatException">
		/// The message or its embedded signature packets are malformed.
		/// </exception>
		/// <exception cref="System.NotSupportedException">
		/// The message uses nested compression.
		/// </exception>
		/// <exception cref="PrivateKeyNotFoundException">
		/// No matching private key could be found.
		/// </exception>
		/// <exception cref="PgpException">
		/// Decryption or the integrity check failed.
		/// </exception>
		/// <exception cref="System.IO.InvalidDataException">
		/// The payload or expanded packet stream exceeds the configured limit.
		/// </exception>
		/// <exception cref="System.IO.IOException">
		/// An I/O error occurred.
		/// </exception>
		/// <exception cref="System.OperationCanceledException">
		/// The operation was canceled.
		/// </exception>
		public DigitalSignatureCollection? DecryptTo (OpenPgpContext context, Stream output, CancellationToken cancellationToken = default)
		{
			return Process (context, output, true, cancellationToken);
		}

		/// <summary>
		/// Asynchronously decrypt an OpenPGP message and write its literal bytes to the output stream.
		/// </summary>
		/// <remarks>
		/// <para>The context's integrity requirements apply. Do not display the output before
		/// successful completion. Discard partial output on failure or cancellation and verify
		/// each returned signature separately.</para>
		/// <para>This method does not parse the payload as MIME, recursively process it or
		/// write plaintext to temporary files.</para>
		/// </remarks>
		/// <param name="context">The caller's OpenPGP context and key retrieval policy.</param>
		/// <param name="output">A writable stream that remains open.</param>
		/// <param name="cancellationToken">The cancellation token.</param>
		/// <returns>The embedded signatures, or <see langword="null"/> for an unsigned payload.</returns>
		/// <exception cref="System.ArgumentNullException">
		/// <paramref name="context"/> or <paramref name="output"/> is <see langword="null"/>.
		/// </exception>
		/// <exception cref="System.ArgumentException">
		/// <paramref name="output"/> is not writable.
		/// </exception>
		/// <exception cref="System.InvalidOperationException">
		/// The block is not a complete encrypted message or the scan did not retain a snapshot.
		/// </exception>
		/// <exception cref="System.ObjectDisposedException">
		/// The document has been disposed.
		/// </exception>
		/// <exception cref="System.FormatException">
		/// The message or its embedded signature packets are malformed.
		/// </exception>
		/// <exception cref="System.NotSupportedException">
		/// The message uses nested compression.
		/// </exception>
		/// <exception cref="PrivateKeyNotFoundException">
		/// No matching private key could be found.
		/// </exception>
		/// <exception cref="PgpException">
		/// Decryption or the integrity check failed.
		/// </exception>
		/// <exception cref="System.IO.InvalidDataException">
		/// The payload or expanded packet stream exceeds the configured limit.
		/// </exception>
		/// <exception cref="System.IO.IOException">
		/// An I/O error occurred.
		/// </exception>
		/// <exception cref="System.OperationCanceledException">
		/// The operation was canceled.
		/// </exception>
		public Task<DigitalSignatureCollection?> DecryptToAsync (OpenPgpContext context, Stream output, CancellationToken cancellationToken = default)
		{
			return ProcessAsync (context, output, true, cancellationToken);
		}
	}
}
