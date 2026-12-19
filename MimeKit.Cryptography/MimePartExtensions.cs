//
// MimePartExtensions.cs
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

namespace MimeKit.Cryptography {
	/// <summary>
	/// Extension methods for discovering inline OpenPGP blocks in MIME parts.
	/// </summary>
	/// <remarks>
	/// These methods operate on the transfer-decoded content of a single <see cref="MimePart"/>
	/// without modifying its headers or content.
	/// </remarks>
	public static class MimePartExtensions
	{
		static Stream OpenContent (MimePart part, CancellationToken cancellationToken)
		{
			if (part == null)
				throw new ArgumentNullException (nameof (part));

			cancellationToken.ThrowIfCancellationRequested ();

			return part.Content?.Open () ?? throw new InvalidOperationException ("The MIME part has no content.");
		}

		/// <summary>
		/// Discover inline OpenPGP blocks in the transfer-decoded content.
		/// </summary>
		/// <remarks>
		/// The scan may reposition the part's content stream. It does not convert the
		/// character set, reformat text, decrypt messages or verify signatures.
		/// Dispose the returned document when it is no longer needed.
		/// </remarks>
		/// <param name="part">The MIME part to scan.</param>
		/// <param name="options">The scan options, or <see langword="null"/> to use the defaults.</param>
		/// <param name="cancellationToken">The cancellation token.</param>
		/// <returns>A document containing the detected blocks in source order.</returns>
		/// <exception cref="System.ArgumentNullException">
		/// <paramref name="part"/> is <see langword="null"/>.
		/// </exception>
		/// <exception cref="System.InvalidOperationException">
		/// The MIME part has no content.
		/// </exception>
		/// <exception cref="System.IO.InvalidDataException">
		/// The decoded length or number of blocks exceeds the configured limit.
		/// </exception>
		/// <exception cref="System.IO.IOException">
		/// An I/O error occurred.
		/// </exception>
		/// <exception cref="System.OperationCanceledException">
		/// The operation was canceled via the cancellation token.
		/// </exception>
		public static OpenPgpDocument ScanOpenPgp (this MimePart part, OpenPgpScanOptions? options = null, CancellationToken cancellationToken = default)
		{
			using var decoded = OpenContent (part, cancellationToken);
			return OpenPgpDocument.Scan (decoded, options, cancellationToken);
		}

		/// <summary>
		/// Asynchronously discover inline OpenPGP blocks in the transfer-decoded content.
		/// </summary>
		/// <remarks>
		/// The scan may reposition the part's content stream. It does not convert the
		/// character set, reformat text, decrypt messages or verify signatures.
		/// Dispose the returned document when it is no longer needed.
		/// </remarks>
		/// <param name="part">The MIME part to scan.</param>
		/// <param name="options">The scan options, or <see langword="null"/> to use the defaults.</param>
		/// <param name="cancellationToken">The cancellation token.</param>
		/// <returns>A document containing the detected blocks in source order.</returns>
		/// <exception cref="System.ArgumentNullException">
		/// <paramref name="part"/> is <see langword="null"/>.
		/// </exception>
		/// <exception cref="System.InvalidOperationException">
		/// The MIME part has no content.
		/// </exception>
		/// <exception cref="System.IO.InvalidDataException">
		/// The decoded length or number of blocks exceeds the configured limit.
		/// </exception>
		/// <exception cref="System.IO.IOException">
		/// An I/O error occurred.
		/// </exception>
		/// <exception cref="System.OperationCanceledException">
		/// The operation was canceled via the cancellation token.
		/// </exception>
		public static async Task<OpenPgpDocument> ScanOpenPgpAsync (this MimePart part, OpenPgpScanOptions? options = null, CancellationToken cancellationToken = default)
		{
			using var decoded = OpenContent (part, cancellationToken);
			return await OpenPgpDocument.ScanAsync (decoded, options, cancellationToken).ConfigureAwait (false);
		}
	}
}
