//
// DkimVerifierBase.cs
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
using System.Threading;
using System.Threading.Tasks;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;

using Org.BouncyCastle.Crypto;
using Org.BouncyCastle.Crypto.Digests;
using Org.BouncyCastle.Crypto.Signers;
using Org.BouncyCastle.Crypto.Parameters;

using MimeKit.IO;
using MimeKit.Utils;

namespace MimeKit.Cryptography {
	/// <summary>
	/// A base class for DKIM and ARC verifiers.
	/// </summary>
	/// <remarks>
	/// The base class for <see cref="DkimVerifier"/> and <see cref="ArcVerifier"/>.
	/// </remarks>
	public abstract class DkimVerifierBase
	{
		int enabledSignatureAlgorithms;

		/// <summary>
		/// Initialize a new instance of the <see cref="DkimVerifierBase"/> class.
		/// </summary>
		/// <remarks>
		/// Initializes the <see cref="DkimVerifierBase"/>.
		/// </remarks>
		/// <param name="resolver">The DNS resolver used to look up the public keys.</param>
		/// <exception cref="System.ArgumentNullException">
		/// <paramref name="resolver"/> is <see langword="null"/>.
		/// </exception>
		protected DkimVerifierBase (IDnsResolver resolver)
		{
			if (resolver == null)
				throw new ArgumentNullException (nameof (resolver));

			DnsResolver = resolver;

			Enable (DkimSignatureAlgorithm.Ed25519Sha256);
			Enable (DkimSignatureAlgorithm.RsaSha256);
			//Enable (DkimSignatureAlgorithm.RsaSha1);
			MinimumRsaKeyLength = 1024;
		}

		/// <summary>
		/// Get the DNS resolver.
		/// </summary>
		/// <remarks>
		/// Gets the DNS resolver used to look up the public keys.
		/// </remarks>
		/// <value>The DNS resolver.</value>
		protected IDnsResolver DnsResolver {
			get; private set;
		}

		/// <summary>
		/// Get or set the minimum allowed RSA key length.
		/// </summary>
		/// <remarks>
		/// <para>Gets the minimum allowed RSA key length.</para>
		/// <note type="security">The DKIM specifications specify a single signing algorithm, RSA,
		/// and recommend key sizes of 1024 to 2048 bits (but require verification of 512-bit keys).
		/// As discussed in US-CERT Vulnerability Note VU#268267, the operational community has
		/// recognized that shorter keys compromise the effectiveness of DKIM. While 1024-bit
		/// signatures are common, stronger signatures are not. Widely used DNS configuration
		/// software places a practical limit on key sizes, because the software only handles a
		/// single 256-octet string in a TXT record, and RSA keys significantly longer than 1024
		/// bits don't fit in 256 octets.</note>
		/// </remarks>
		/// <value>The minimum allowed RSA key length.</value>
		public int MinimumRsaKeyLength {
			get; set;
		}

		/// <summary>
		/// Enable a DKIM signature algorithm.
		/// </summary>
		/// <remarks>
		/// <para>Enables the specified DKIM signature algorithm.</para>
		/// <note type="security">Due to the recognized weakness of the SHA-1 hash algorithm
		/// and the wide availability of the SHA-256 hash algorithm (it has been a required
		/// part of DKIM since it was originally standardized in 2007), it is recommended
		/// that <see cref="DkimSignatureAlgorithm.RsaSha1"/> NOT be enabled.</note>
		/// </remarks>
		/// <param name="algorithm">The DKIM signature algorithm.</param>
		public void Enable (DkimSignatureAlgorithm algorithm)
		{
			enabledSignatureAlgorithms |= 1 << (int) algorithm;
		}

		/// <summary>
		/// Disable a DKIM signature algorithm.
		/// </summary>
		/// <remarks>
		/// <para>Disables the specified DKIM signature algorithm.</para>
		/// <note type="security">Due to the recognized weakness of the SHA-1 hash algorithm
		/// and the wide availability of the SHA-256 hash algorithm (it has been a required
		/// part of DKIM since it was originally standardized in 2007), it is recommended
		/// that <see cref="DkimSignatureAlgorithm.RsaSha1"/> NOT be enabled.</note>
		/// </remarks>
		/// <param name="algorithm">The DKIM signature algorithm.</param>
		public void Disable (DkimSignatureAlgorithm algorithm)
		{
			enabledSignatureAlgorithms &= ~(1 << (int) algorithm);
		}

		/// <summary>
		/// Check whether a DKIM signature algorithm is enabled.
		/// </summary>
		/// <remarks>
		/// <para>Determines whether the specified DKIM signature algorithm is enabled.</para>
		/// <note type="security">Due to the recognized weakness of the SHA-1 hash algorithm
		/// and the wide availability of the SHA-256 hash algorithm (it has been a required
		/// part of DKIM since it was originally standardized in 2007), it is recommended
		/// that <see cref="DkimSignatureAlgorithm.RsaSha1"/> NOT be enabled.</note>
		/// </remarks>
		/// <returns><see langword="true" /> if the specified DKIM signature algorithm is enabled; otherwise, <see langword="false" />.</returns>
		/// <param name="algorithm">The DKIM signature algorithm.</param>
		public bool IsEnabled (DkimSignatureAlgorithm algorithm)
		{
			return (enabledSignatureAlgorithms & (1 << (int) algorithm)) != 0;
		}

		static bool SupportsDnsTxtQueryMethod (string methods)
		{
			foreach (var method in TagValueList.SplitColonList (methods)) {
				if (method.Equals ("dns/txt", StringComparison.OrdinalIgnoreCase))
					return true;
			}

			return false;
		}

		static bool TryGetKeyRecordName (string methods, string domain, string selector, [NotNullWhen (true)] out string? name, [NotNullWhen (false)] out DkimPublicKeyLookupResult? error)
		{
			name = null;

			if (!SupportsDnsTxtQueryMethod (methods)) {
				error = DkimPublicKeyLookupResult.PermError (string.Format (CultureInfo.InvariantCulture, "unsupported query method: q={0}", methods));
				return false;
			}

			if (!DnsDomainName.TryNormalize (domain, out var normalizedDomain)) {
				error = DkimPublicKeyLookupResult.PermError ("invalid domain");
				return false;
			}

			if (!DnsDomainName.TryNormalize (selector, out var normalizedSelector) || !DnsDomainName.TryCombine (normalizedSelector + "._domainkey", normalizedDomain, out name)) {
				error = DkimPublicKeyLookupResult.PermError ("invalid selector");
				return false;
			}

			error = null;

			return true;
		}

		static DkimPublicKeyLookupResult GetPublicKeyRecord (DnsTxtResponse? response, DkimSignatureAlgorithm algorithm)
		{
			if (response is null)
				return DkimPublicKeyLookupResult.TempError ("key query failed");

			switch (response.Status) {
			case DnsQueryStatus.Success:
				break;
			case DnsQueryStatus.NonExistentDomain:
				return DkimPublicKeyLookupResult.PermError ("no key for signature");
			default:
				return DkimPublicKeyLookupResult.TempError ("key query failed");
			}

			bool incompatible = false;

			// Note: If multiple key records are returned, the order is unspecified and the verifier may choose any
			// one of them. Use the first valid record that is compatible with the signature algorithm.
			for (int i = 0; i < response.Records.Count; i++) {
				if (!DkimPublicKeyRecord.TryParse (response.Records[i], out var record))
					continue;

				if (!record.IsCompatible (algorithm)) {
					incompatible = true;
					continue;
				}

				if (record.IsRevoked)
					return DkimPublicKeyLookupResult.PermError ("key revoked");

				return new DkimPublicKeyLookupResult (DkimPublicKeyLookupStatus.Success, record, null, null);
			}

			if (incompatible)
				return DkimPublicKeyLookupResult.PermError ("inappropriate key algorithm");

			if (response.Records.Count == 0)
				return DkimPublicKeyLookupResult.PermError ("no key for signature");

			return DkimPublicKeyLookupResult.PermError ("key syntax error");
		}

		internal DkimPublicKeyLookupResult LookupPublicKey (string methods, string domain, string selector, DkimSignatureAlgorithm algorithm, CancellationToken cancellationToken)
		{
			DnsTxtResponse? response;

			if (!TryGetKeyRecordName (methods, domain, selector, out var name, out var error))
				return error;

			try {
				response = DnsResolver.QueryTxt (name, cancellationToken);
			} catch (OperationCanceledException) {
				throw;
			} catch (Exception ex) {
				return DkimPublicKeyLookupResult.TempError ("key query failed", ex);
			}

			return GetPublicKeyRecord (response, algorithm);
		}

		internal async Task<DkimPublicKeyLookupResult> LookupPublicKeyAsync (string methods, string domain, string selector, DkimSignatureAlgorithm algorithm, CancellationToken cancellationToken)
		{
			DnsTxtResponse? response;

			if (!TryGetKeyRecordName (methods, domain, selector, out var name, out var error))
				return error;

			try {
				response = await DnsResolver.QueryTxtAsync (name, cancellationToken).ConfigureAwait (false);
			} catch (OperationCanceledException) {
				throw;
			} catch (Exception ex) {
				return DkimPublicKeyLookupResult.TempError ("key query failed", ex);
			}

			return GetPublicKeyRecord (response, algorithm);
		}

		internal DkimPublicKeyLookupResult LookupPublicKey (DkimSignatureInfo info, CancellationToken cancellationToken)
		{
			return LookupPublicKey (info.QueryMethods, info.Domain, info.Selector, info.SignatureAlgorithm, cancellationToken);
		}

		internal Task<DkimPublicKeyLookupResult> LookupPublicKeyAsync (DkimSignatureInfo info, CancellationToken cancellationToken)
		{
			return LookupPublicKeyAsync (info.QueryMethods, info.Domain, info.Selector, info.SignatureAlgorithm, cancellationToken);
		}

		internal DkimSignatureStatus GetVerificationKey (DkimPublicKeyLookupResult lookup, out AsymmetricKeyParameter? key, out string? reason)
		{
			key = null;

			switch (lookup.Status) {
			case DkimPublicKeyLookupStatus.TempError:
				reason = lookup.Reason;
				return DkimSignatureStatus.TempError;
			case DkimPublicKeyLookupStatus.PermError:
				reason = lookup.Reason;
				return DkimSignatureStatus.PermError;
			}

			var publicKey = lookup.Record!.PublicKey!;

			if ((publicKey is RsaKeyParameters rsa) && rsa.Modulus.BitLength < MinimumRsaKeyLength) {
				reason = "key too short";
				return DkimSignatureStatus.Policy;
			}

			key = publicKey;
			reason = null;

			return DkimSignatureStatus.Pass;
		}

		static bool IsAlpha (byte c)
		{
			return (c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z');
		}

		static bool IsTagNameChar (byte c)
		{
			return IsAlpha (c) || (c >= '0' && c <= '9') || c == '_';
		}

		// Parse RFC 6376 tag lists directly from the wire, without RFC 2047 decoding.
		internal static Dictionary<string, string> ParseParameterTags (HeaderId header, ReadOnlySpan<byte> signature)
		{
			var parameters = new Dictionary<string, string> ();
			using var token = new ByteArrayBuilder (64);
			int index = 0;

			while (index < signature.Length) {
				while (index < signature.Length && signature[index].IsWhitespace ())
					index++;

				if (index >= signature.Length)
					break;

				if (!IsAlpha (signature[index]))
					throw new FormatException (string.Format ("Malformed {0} value.", header.ToHeaderName ()));

				// tag-name = ALPHA *ALNUMPUNC (rfc6376, section 3.2)
				token.Clear ();
				while (index < signature.Length && IsTagNameChar (signature[index]))
					token.Append (signature[index++]);

				var name = Encoding.ASCII.GetString (token.GetBuffer (), 0, token.Length);

				while (index < signature.Length && signature[index].IsWhitespace ())
					index++;

				if (index >= signature.Length || signature[index] != (byte) '=')
					throw new FormatException (string.Format ("Malformed {0} value.", header.ToHeaderName ()));

				token.Clear ();
				index++;

				while (index < signature.Length && signature[index] != (byte) ';') {
					if (!signature[index].IsWhitespace ())
						token.Append (signature[index]);
					index++;
				}

				if (parameters.ContainsKey (name))
					throw new FormatException (string.Format ("Malformed {0} value: duplicate parameter '{1}'.", header.ToHeaderName (), name));

				parameters.Add (name, Encoding.UTF8.GetString (token.GetBuffer (), 0, token.Length));

				// skip over ';'
				index++;
			}

			return parameters;
		}

		struct NumericTag
		{
			public long? Value;
			bool seen;

			public void Read (ReadOnlySpan<byte> digits, int maxDigits)
			{
				Value = null;

				if (seen)
					return;

				seen = true;
				if (digits.IsEmpty || digits.Length > maxDigits)
					return;

				long number = 0;

				foreach (byte c in digits) {
					int digit = c - '0';

					if ((uint) digit > 9 || number > (long.MaxValue - digit) / 10)
						return;

					number = number * 10 + digit;
				}

				Value = number;
			}

			public readonly DateTimeOffset? ToTimestamp ()
			{
				if (Value.HasValue && Value.Value <= DateTimeOffset.MaxValue.ToUnixTimeSeconds ())
					return DateTimeOffset.FromUnixTimeSeconds (Value.Value);

				return null;
			}
		}

		static ReadOnlySpan<byte> TrimWhiteSpace (ReadOnlySpan<byte> text)
		{
			int start = 0, end = text.Length;

			while (start < end && text[start].IsWhitespace ())
				start++;

			while (end > start && text[end - 1].IsWhitespace ())
				end--;

			return text.Slice (start, end - start);
		}

		// The verification parser removes whitespace even within tag values and stops at the
		// first syntax error. Neither behavior should turn malformed or duplicate evidence into
		// a timestamp or hide an independently usable tag elsewhere in the signature.
		internal static void ReadSignatureDiagnostics (ReadOnlySpan<byte> signature, out DateTimeOffset? created, out DateTimeOffset? expires, out int? limit)
		{
			NumericTag creation = default, expiration = default, length = default;

			while (!signature.IsEmpty) {
				int end = signature.IndexOf ((byte) ';');
				var tag = end == -1 ? signature : signature.Slice (0, end);
				int equals = tag.IndexOf ((byte) '=');

				signature = end == -1 ? default : signature.Slice (end + 1);

				if (equals == -1)
					continue;

				var name = TrimWhiteSpace (tag.Slice (0, equals));

				if (name.Length != 1)
					continue;

				var digits = TrimWhiteSpace (tag.Slice (equals + 1));

				switch (name[0]) {
				case (byte) 't': creation.Read (digits, 12); break;
				case (byte) 'x': expiration.Read (digits, 12); break;
				case (byte) 'l': length.Read (digits, 76); break;
				}
			}

			created = creation.ToTimestamp ();
			expires = !creation.Value.HasValue || expiration.Value > creation.Value ? expiration.ToTimestamp () : null;
			limit = length.Value <= int.MaxValue ? (int?) length.Value : null;
		}

		internal static void ValidateCommonParameters (string header, IDictionary<string, string> parameters, out DkimSignatureAlgorithm algorithm,
			[NotNull] out string? d, [NotNull] out string? s, [NotNull] out string? q, [NotNull] out string? b)
		{
			if (!parameters.TryGetValue ("a", out string? a))
				throw new FormatException (string.Format ("Malformed {0} header: no signature algorithm parameter detected.", header));

			switch (a.ToLowerInvariant ()) {
			case "ed25519-sha256": algorithm = DkimSignatureAlgorithm.Ed25519Sha256; break;
			case "rsa-sha256": algorithm = DkimSignatureAlgorithm.RsaSha256; break;
			case "rsa-sha1": algorithm = DkimSignatureAlgorithm.RsaSha1; break;
			default: throw new FormatException (string.Format ("Unrecognized {0} algorithm parameter: a={1}", header, a));
			}

			if (!parameters.TryGetValue ("d", out d))
				throw new FormatException (string.Format ("Malformed {0} header: no domain parameter detected.", header));

			if (d.Length == 0)
				throw new FormatException (string.Format ("Malformed {0} header: empty domain parameter detected.", header));

			if (!parameters.TryGetValue ("s", out s))
				throw new FormatException (string.Format ("Malformed {0} header: no selector parameter detected.", header));

			if (s.Length == 0)
				throw new FormatException (string.Format ("Malformed {0} header: empty selector parameter detected.", header));

			if (!parameters.TryGetValue ("q", out q))
				q = "dns/txt";

			if (!parameters.TryGetValue ("b", out b))
				throw new FormatException (string.Format ("Malformed {0} header: no signature parameter detected.", header));

			if (b.Length == 0)
				throw new FormatException (string.Format ("Malformed {0} header: empty signature parameter detected.", header));

			if (parameters.TryGetValue ("t", out string? t)) {
				if (!long.TryParse (t, NumberStyles.None, CultureInfo.InvariantCulture, out _))
					throw new FormatException (string.Format ("Malformed {0} header: invalid timestamp parameter: t={1}.", header, t));
			}
		}

		internal static void ValidateCommonSignatureParameters (string header, IDictionary<string, string> parameters, out DkimSignatureAlgorithm algorithm, out DkimCanonicalizationAlgorithm headerAlgorithm,
			out DkimCanonicalizationAlgorithm bodyAlgorithm, out string d, out string s, out string q, out string[] headers, [NotNull] out string? bh, out string b, out int maxLength)
		{
			ValidateCommonParameters (header, parameters, out algorithm, out d, out s, out q, out b);

			if (parameters.TryGetValue ("l", out string? l)) {
				if (!int.TryParse (l, NumberStyles.None, CultureInfo.InvariantCulture, out maxLength) || maxLength < 0)
					throw new FormatException (string.Format ("Malformed {0} header: invalid length parameter: l={1}", header, l));
			} else {
				maxLength = -1;
			}

			if (parameters.TryGetValue ("c", out string? c)) {
				var tokens = c.ToLowerInvariant ().Split ('/');

				if (tokens.Length == 0 || tokens.Length > 2)
					throw new FormatException (string.Format ("Malformed {0} header: invalid canonicalization parameter: c={1}", header, c));

				switch (tokens[0]) {
				case "relaxed": headerAlgorithm = DkimCanonicalizationAlgorithm.Relaxed; break;
				case "simple": headerAlgorithm = DkimCanonicalizationAlgorithm.Simple; break;
				default: throw new FormatException (string.Format ("Malformed {0} header: invalid canonicalization parameter: c={1}", header, c));
				}

				if (tokens.Length == 2) {
					switch (tokens[1]) {
					case "relaxed": bodyAlgorithm = DkimCanonicalizationAlgorithm.Relaxed; break;
					case "simple": bodyAlgorithm = DkimCanonicalizationAlgorithm.Simple; break;
					default: throw new FormatException (string.Format ("Malformed {0} header: invalid canonicalization parameter: c={1}", header, c));
					}
				} else {
					bodyAlgorithm = DkimCanonicalizationAlgorithm.Simple;
				}
			} else {
				headerAlgorithm = DkimCanonicalizationAlgorithm.Simple;
				bodyAlgorithm = DkimCanonicalizationAlgorithm.Simple;
			}

			if (!parameters.TryGetValue ("h", out string? h))
				throw new FormatException (string.Format ("Malformed {0} header: no signed header parameter detected.", header));

			headers = h.Split (':');

			if (!parameters.TryGetValue ("bh", out bh))
				throw new FormatException (string.Format ("Malformed {0} header: no body hash parameter detected.", header));
		}

		internal static void WriteHeaderRelaxed (FormatOptions options, Stream stream, Header header, bool isDkimSignature)
		{
			// o  Convert all header field names (not the header field values) to
			//    lowercase.  For example, convert "SUBJect: AbC" to "subject: AbC".
			var name = Encoding.ASCII.GetBytes (header.Field.ToLowerInvariant ());
			var rawValue = header.GetRawValue (options);
			int index = 0;

			// o  Delete any WSP characters remaining before and after the colon
			//    separating the header field name from the header field value.  The
			//    colon separator MUST be retained.
			stream.Write (name, 0, name.Length);
			stream.WriteByte ((byte) ':');

			// trim leading whitespace...
			while (index < rawValue.Length && rawValue[index].IsWhitespace ())
				index++;

			while (index < rawValue.Length) {
				int startIndex = index;

				// look for the first non-whitespace character
				while (index < rawValue.Length && rawValue[index].IsWhitespace ())
					index++;

				// o  Delete all WSP characters at the end of each unfolded header field
				//    value.
				if (index >= rawValue.Length)
					break;

				// o  Convert all sequences of one or more WSP characters to a single SP
				//    character.  WSP characters here include those before and after a
				//    line folding boundary.
				if (index > startIndex)
					stream.WriteByte ((byte) ' ');

				startIndex = index;

				while (index < rawValue.Length && !rawValue[index].IsWhitespace ())
					index++;

				if (index > startIndex)
					stream.Write (rawValue, startIndex, index - startIndex);
			}

			if (!isDkimSignature)
				stream.Write (options.NewLineBytes, 0, options.NewLineBytes.Length);
		}

		internal static void WriteHeaderSimple (FormatOptions options, Stream stream, Header header, bool isDkimSignature)
		{
			var rawValue = header.GetRawValue (options);
			int rawLength = rawValue.Length;

			if (isDkimSignature && rawLength > 0 && rawValue[rawLength - 1] == (byte) '\n') {
				rawLength--;

				if (rawLength > 0 && rawValue[rawLength - 1] == (byte) '\r')
					rawLength--;
			}

			stream.Write (header.RawField, 0, header.RawField.Length);
			stream.Write (Header.Colon, 0, Header.Colon.Length);
			stream.Write (rawValue, 0, rawLength);
		}

		/// <summary>
		/// Create the digest signing context.
		/// </summary>
		/// <remarks>
		/// Creates a new digest signing context that uses the specified algorithm.
		/// </remarks>
		/// <param name="algorithm">The DKIM signature algorithm.</param>
		/// <param name="key">The public key.</param>
		/// <returns>The digest signer.</returns>
		internal virtual ISigner CreateVerifyContext (DkimSignatureAlgorithm algorithm, AsymmetricKeyParameter key)
		{
#if ENABLE_NATIVE_DKIM
			return new SystemSecuritySigner (algorithm, key.AsAsymmetricAlgorithm ());
#else
			ISigner signer;

			switch (algorithm) {
			case DkimSignatureAlgorithm.RsaSha1:
				signer = new RsaDigestSigner (new Sha1Digest ());
				break;
			case DkimSignatureAlgorithm.RsaSha256:
				signer = new RsaDigestSigner (new Sha256Digest ());
				break;
			case DkimSignatureAlgorithm.Ed25519Sha256:
				signer = new Ed25519DigestSigner (new Sha256Digest ());
				break;
			default:
				throw new NotSupportedException (string.Format ("{0} is not supported.", algorithm));
			}

			signer.Init (key.IsPrivate, key);

			return signer;
#endif
		}

		internal static void WriteHeaders (FormatOptions options, MimeMessage message, IList<string> fields, DkimCanonicalizationAlgorithm headerCanonicalizationAlgorithm, Stream stream)
		{
			var headers = message.Body != null ? MimeMessage.MergeHeaders (message.Headers, message.Body) : message.Headers;
			var lookup = new Dictionary<string, Stack<Header>> (StringComparer.OrdinalIgnoreCase);

			for (int i = 0; i < fields.Count; i++) {
				if (!lookup.ContainsKey (fields[i]))
					lookup.Add (fields[i], new Stack<Header> ());
			}

			foreach (var header in headers) {
				if (lookup.TryGetValue (header.Field, out var stack))
					stack.Push (header);
			}

			for (int i = 0; i < fields.Count; i++) {
				var stack = lookup[fields[i]];
				if (stack.Count == 0)
					continue;

				// Repeated fields are signed from the bottom of the header block to the top.
				var header = stack.Pop ();

				switch (headerCanonicalizationAlgorithm) {
				case DkimCanonicalizationAlgorithm.Relaxed:
					WriteHeaderRelaxed (options, stream, header, false);
					break;
				default:
					WriteHeaderSimple (options, stream, header, false);
					break;
				}
			}
		}

		internal static Header GetSignedSignatureHeader (Header header)
		{
			// modify the raw DKIM-Signature header value by chopping off the signature value after the "b="
			var rawValue = (byte[]) header.RawValue.Clone ();
			int length = 0, index = 0;

			do {
				while (index < rawValue.Length && rawValue[index].IsWhitespace ())
					index++;

				if (index + 2 < rawValue.Length) {
					var param = (char) rawValue[index++];

					while (index < rawValue.Length && rawValue[index].IsWhitespace ())
						index++;

					if (index < rawValue.Length && rawValue[index] == (byte) '=' && param == 'b') {
						length = ++index;

						while (index < rawValue.Length && rawValue[index] != (byte) ';')
							index++;

						if (index == rawValue.Length && rawValue[index - 1] == (byte) '\n') {
							index--;

							if (rawValue[index - 1] == (byte) '\r')
								index--;
						}

						break;
					}
				}

				while (index < rawValue.Length && rawValue[index] != (byte) ';')
					index++;

				if (index < rawValue.Length)
					index++;
			} while (index < rawValue.Length);

			if (index == rawValue.Length)
				throw new FormatException (string.Format ("Malformed {0} header: missing signature parameter.", header.Id.ToHeaderName ()));

			while (index < rawValue.Length)
				rawValue[length++] = rawValue[index++];

			Array.Resize (ref rawValue, length);

			return new Header (header.Options, header.RawField, header.Field.Length, rawValue, false);
		}

		/// <summary>
		/// Verify the hash of the message body.
		/// </summary>
		/// <remarks>
		/// Verifies the hash of the message body.
		/// </remarks>
		/// <param name="options">The formatting options.</param>
		/// <param name="message">The signed MIME message.</param>
		/// <param name="signatureAlgorithm">The algorithm used to sign the message.</param>
		/// <param name="canonicalizationAlgorithm">The algorithm used to canonicalize the message body.</param>
		/// <param name="maxLength">The max length of the message body to hash or <c>-1</c> to hash the entire message body.</param>
		/// <param name="bodyHash">The expected message body hash encoded in base64.</param>
		/// <returns><see langword="true" /> if the calculated body hash matches <paramref name="bodyHash"/>; otherwise, <see langword="false" />.</returns>
		protected static bool VerifyBodyHash (FormatOptions options, MimeMessage message, DkimSignatureAlgorithm signatureAlgorithm, DkimCanonicalizationAlgorithm canonicalizationAlgorithm, int maxLength, string bodyHash)
		{
			var hash = message.HashBody (options, signatureAlgorithm, canonicalizationAlgorithm, maxLength);

			return Convert.ToBase64String (hash) == bodyHash;
		}

		internal static DkimSignatureStatus VerifyBodyHash (FormatOptions options, MimeMessage message, DkimSignatureAlgorithm signatureAlgorithm,
			DkimCanonicalizationAlgorithm canonicalizationAlgorithm, int maxLength, string bodyHash, out long canonicalizedLength,
			out DkimBodyCoverage coverage, out DkimCryptographicValidity validity, out string? reason)
		{
			var hash = message.HashBody (options, signatureAlgorithm, canonicalizationAlgorithm, maxLength, out canonicalizedLength);

			// RFC 6376, Section 3.5: l= MUST NOT exceed the canonicalized length, even if bh= matches.
			if (maxLength > canonicalizedLength) {
				reason = "body length limit exceeds canonicalized body length";
				coverage = DkimBodyCoverage.LengthExceedsBody;
				validity = DkimCryptographicValidity.NotVerified;
				return DkimSignatureStatus.PermError;
			}

			coverage = maxLength == -1 || maxLength == canonicalizedLength ? DkimBodyCoverage.Full : DkimBodyCoverage.Partial;
			validity = CheckBodyHash (hash, bodyHash);
			if (validity != DkimCryptographicValidity.Valid) {
				reason = "body hash did not verify";
				return DkimSignatureStatus.Fail;
			}

			reason = null;
			return DkimSignatureStatus.Pass;
		}

		static DkimCryptographicValidity CheckBodyHash (byte[] hash, string bodyHash)
		{
			string encoded = Convert.ToBase64String (hash);

			if (encoded == bodyHash)
				return DkimCryptographicValidity.Valid;

			// Preserve the historical literal comparison for authentication. A malformed digest
			// is not evidence that two cryptographic hashes differ.
			if (bodyHash?.Length == encoded.Length) {
				try {
					var expected = Convert.FromBase64String (bodyHash);

					if (expected.Length == hash.Length && !hash.AsSpan ().SequenceEqual (expected))
						return DkimCryptographicValidity.Invalid;
				} catch (FormatException) {
					// The existing authentication result for an unusable bh= is Fail.
				}
			}

			return DkimCryptographicValidity.NotVerified;
		}

		/// <summary>
		/// Verify the signature of the message headers.
		/// </summary>
		/// <remarks>
		/// Verifies the signature of the message headers.
		/// </remarks>
		/// <param name="options">The formatting options.</param>
		/// <param name="message">The signed MIME message.</param>
		/// <param name="dkimSignature">The DKIM-Signature or ARC-Message-Signature header.</param>
		/// <param name="signatureAlgorithm">The algorithm used to sign the message headers.</param>
		/// <param name="key">The public key used to verify the signature.</param>
		/// <param name="headers">The list of headers that were signed.</param>
		/// <param name="canonicalizationAlgorithm">The algorithm used to canonicalize the headers.</param>
		/// <param name="signature">The expected signature of the headers encoded in base64.</param>
		/// <returns><see langword="true" /> if the calculated signature matches <paramref name="signature"/>; otherwise, <see langword="false" />.</returns>
		protected bool VerifySignature (FormatOptions options, MimeMessage message, Header dkimSignature, DkimSignatureAlgorithm signatureAlgorithm, AsymmetricKeyParameter key, string[] headers, DkimCanonicalizationAlgorithm canonicalizationAlgorithm, string signature)
		{
			using (var stream = new DkimSignatureStream (CreateVerifyContext (signatureAlgorithm, key))) {
				using (var filtered = new FilteredStream (stream)) {
					filtered.Add (options.CreateNewLineFilter ());

					WriteHeaders (options, message, headers, canonicalizationAlgorithm, filtered);

					// now include the DKIM-Signature header that we are verifying,
					// but only after removing the "b=" signature value.
					var header = GetSignedSignatureHeader (dkimSignature);

					switch (canonicalizationAlgorithm) {
					case DkimCanonicalizationAlgorithm.Relaxed:
						WriteHeaderRelaxed (options, filtered, header, true);
						break;
					default:
						WriteHeaderSimple (options, filtered, header, true);
						break;
					}

					filtered.Flush ();
				}

				return stream.VerifySignature (signature);
			}
		}
	}

	enum DkimPublicKeyLookupStatus
	{
		Success,
		PermError,
		TempError
	}

	sealed class DkimSignatureInfo
	{
		public DkimSignatureInfo (FormatOptions options, Header header, DkimSignatureAlgorithm signatureAlgorithm, string domain, string selector, string queryMethods, string signature)
		{
			SignatureAlgorithm = signatureAlgorithm;
			QueryMethods = queryMethods;
			Signature = signature;
			Selector = selector;
			Options = options;
			Domain = domain;
			Header = header;
		}

		public FormatOptions Options { get; }

		public Header Header { get; }

		public DkimSignatureAlgorithm SignatureAlgorithm { get; }

		public DkimCanonicalizationAlgorithm HeaderAlgorithm { get; set; }

		public string Domain { get; }

		public string Selector { get; }

		public string QueryMethods { get; }

		public string Signature { get; }

		public string[]? Headers { get; set; }

		public string? AgentOrUserIdentifier { get; set; }
	}

	sealed class DkimPublicKeyLookupResult
	{
		public DkimPublicKeyLookupResult (DkimPublicKeyLookupStatus status, DkimPublicKeyRecord? record, string? reason, Exception? exception)
		{
			Exception = exception;
			Status = status;
			Record = record;
			Reason = reason;
		}

		public DkimPublicKeyLookupStatus Status { get; }

		public DkimPublicKeyRecord? Record { get; }

		public string? Reason { get; }

		public Exception? Exception { get; }

		public static DkimPublicKeyLookupResult PermError (string reason)
		{
			return new DkimPublicKeyLookupResult (DkimPublicKeyLookupStatus.PermError, null, reason, null);
		}

		public static DkimPublicKeyLookupResult TempError (string reason, Exception? exception = null)
		{
			return new DkimPublicKeyLookupResult (DkimPublicKeyLookupStatus.TempError, null, reason, exception);
		}
	}
}
