//
// TextUtils.cs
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
using System.Diagnostics.CodeAnalysis;

namespace MimeKit.Text {
	/// <summary>
	/// Utilities for working with plain text.
	/// </summary>
	/// <remarks>
	/// Use <see cref="TryFindUrl"/> to locate links in plain text without converting it to HTML.
	/// For example, a text editor can use the matched range to mark a bare email address as a
	/// hyperlink while using the returned <c>mailto:</c> destination as its target.
	/// </remarks>
	public static class TextUtils
	{
		static readonly UrlScanner scanner = new UrlScanner ();

		static TextUtils ()
		{
			foreach (var pattern in TextConverter.UrlPatterns)
				scanner.Add (pattern);
		}

		/// <summary>
		/// Find the first URL or email address in plain text.
		/// </summary>
		/// <remarks>
		/// Uses the same link recognition rules as <see cref="TextToHtml"/> and <see cref="FlowedToHtml"/>.
		/// To find the next match, search the slice beginning at <c>index + length</c>.
		/// A match does not imply that its destination is safe to open.
		/// </remarks>
		/// <param name="text">The text to search.</param>
		/// <param name="index">The zero-based UTF-16 offset in the supplied span, or zero if no match was found.</param>
		/// <param name="length">The length of the matched display text in UTF-16 code units, or zero if no match was found.</param>
		/// <param name="href">The link destination, including any inferred prefix, or <see langword="null"/> if no match was found.</param>
		/// <returns><see langword="true"/> if a match was found; otherwise, <see langword="false"/>.</returns>
		public static bool TryFindUrl (ReadOnlySpan<char> text, out int index, out int length, [NotNullWhen (true)] out string? href)
		{
			if (scanner.Scan (text, 0, text.Length, out var match)) {
				index = match.StartIndex;
				length = match.EndIndex - index;
				href = match.Prefix + text.Slice (index, length).ToString ();
				return true;
			}

			index = length = 0;
			href = null;

			return false;
		}
	}
}
