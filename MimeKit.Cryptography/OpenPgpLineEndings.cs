//
// OpenPgpLineEndings.cs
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

using Org.BouncyCastle.Bcpg.OpenPgp;

namespace MimeKit.Cryptography {
	internal struct OpenPgpLineEndings
	{
		bool bareCR, pendingCR;

		// A CRLF can span two buffers.
		public void Update (ReadOnlySpan<byte> input)
		{
			if (bareCR)
				return;

			while (!input.IsEmpty) {
				if (pendingCR && input[0] != (byte) '\n') {
					bareCR = true;
					return;
				}

				int index = input.IndexOf ((byte) '\r');
				pendingCR = index >= 0;
				if (!pendingCR)
					break;

				input = input.Slice (index + 1);
			}
		}

		public readonly DigitalSignatureCollection CheckSignatures (DigitalSignatureCollection signatures)
		{
			// OpenPGP canonical text treats a bare CR as a newline, but MIME does not.
			if (bareCR || pendingCR) {
				foreach (var signature in signatures) {
					if (signature is OpenPgpDigitalSignature pgp && (pgp.SignatureType == PgpSignature.CanonicalTextDocument ||
						pgp.OnePassSignature?.SignatureType == PgpSignature.CanonicalTextDocument))
						pgp.Invalidate ();
				}
			}

			return signatures;
		}
	}
}
