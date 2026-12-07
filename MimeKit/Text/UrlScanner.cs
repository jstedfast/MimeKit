//
// UrlScanner.cs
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
using System.Collections;
using System.Globalization;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;

namespace MimeKit.Text {
	class UrlMatch
	{
		public readonly string Pattern;
		public readonly string Prefix;
		public int StartIndex;
		public int EndIndex;

		public UrlMatch (string pattern, string prefix)
		{
			Pattern = pattern;
			Prefix = prefix;
		}
	}

	enum UrlPatternType {
		Addrspec,
		MailTo,
		File,
		News,
		Web
	}

	class UrlPattern
	{
		public readonly UrlPatternType Type;
		public readonly string Pattern;
		public readonly string Prefix;

		public UrlPattern (UrlPatternType type, string pattern, string prefix)
		{
			Pattern = pattern;
			Prefix = prefix;
			Type = type;
		}
	}

	class UrlScanner
	{
		delegate bool GetIndexDelegate (UrlMatch match, ReadOnlySpan<char> input, int startIndex, int matchIndex, int endIndex);
		const string AtomCharacters = "!#$%&'*+-/=?^_`{|}~";
		const string UrlSafeCharacters = "$-_.+!*'(),{}|\\^~[]`#%\";/?:@&=";

		// rfc5321, section 4.5.3.1.1: The maximum total length of a user name or other local-part is 64 octets.
		const int MaxLocalPartLength = 64;

		// rfc5321, section 4.5.3.1.2: The maximum total length of a domain name or number is 255 octets.
		const int MaxDomainLength = 255;

		// rfc1035, section 2.3.4: Labels are limited to 63 octets or less.
		const int MaxLabelLength = 63;

		// Every pattern contains exactly one anchor character and the anchor character determines which patterns need to be
		// checked. Since the portion of each pattern that precedes its anchor does not contain any anchor characters, the
		// patterns that match at an earlier anchor always start before the patterns that match at a later anchor.
		const char AddrspecAnchor = '@';
		const char SchemeAnchor = ':';
		const char HostAnchor = '.';

		readonly List<AnchoredPattern> addrspecPatterns = new List<AnchoredPattern> ();
		readonly List<AnchoredPattern> schemePatterns = new List<AnchoredPattern> ();
		readonly List<AnchoredPattern> hostPatterns = new List<AnchoredPattern> ();

		readonly struct AnchoredPattern
		{
			public readonly UrlPattern Url;

			// The offset of the anchor character within the pattern.
			public readonly int AnchorOffset;

			public AnchoredPattern (UrlPattern url, int anchorOffset)
			{
				AnchorOffset = anchorOffset;
				Url = url;
			}
		}

		public UrlScanner ()
		{
		}

		static bool IsAnchor (char c)
		{
			return c == AddrspecAnchor || c == SchemeAnchor || c == HostAnchor;
		}

		public void Add (UrlPattern pattern)
		{
			int anchorOffset = -1;

			for (int i = 0; i < pattern.Pattern.Length; i++) {
				if (IsAnchor (pattern.Pattern[i])) {
					if (anchorOffset != -1)
						throw new ArgumentException ("The pattern must contain exactly one anchor character.", nameof (pattern));

					anchorOffset = i;
				}
			}

			if (anchorOffset == -1)
				throw new ArgumentException ("The pattern must contain exactly one anchor character.", nameof (pattern));

			List<AnchoredPattern> list;

			switch (pattern.Pattern[anchorOffset]) {
			case AddrspecAnchor: list = addrspecPatterns; break;
			case SchemeAnchor: list = schemePatterns; break;
			default: list = hostPatterns; break;
			}

			// Note: Keep the patterns sorted such that the patterns that would start earliest in the text are checked first and,
			// for patterns that would start at the same offset, the longest patterns are checked first (i.e. leftmost-longest).
			int index = 0;

			while (index < list.Count && (list[index].AnchorOffset > anchorOffset || (list[index].AnchorOffset == anchorOffset && list[index].Url.Pattern.Length >= pattern.Pattern.Length)))
				index++;

			list.Insert (index, new AnchoredPattern (pattern, anchorOffset));
		}

		static char ToLowerAscii (char c)
		{
			return c >= 'A' && c <= 'Z' ? (char) (c + 32) : c;
		}

		// Note: Pattern matching only folds the case of ASCII letters so that it is culture-invariant.
		static bool IsMatch (string pattern, ReadOnlySpan<char> text, int index)
		{
			for (int i = 0; i < pattern.Length; i++) {
				if (ToLowerAscii (text[index + i]) != ToLowerAscii (pattern[i]))
					return false;
			}

			return true;
		}

		public bool Scan (char[] text, int startIndex, int count, [NotNullWhen (true)] out UrlMatch? match)
		{
			return Scan (text.AsSpan (), startIndex, count, out match);
		}

		public bool Scan (ReadOnlySpan<char> text, int startIndex, int count, [NotNullWhen (true)] out UrlMatch? match)
		{
			int endIndex = startIndex + count;
			int searchIndex = startIndex;
			int anchorIndex;

			// Note: If a pattern is found but it is not part of a valid URL (e.g. a lone '@'), keep searching the remainder of
			// the text. Each failed candidate only examines a bounded amount of text around the pattern, so this remains linear.
			while (searchIndex < endIndex && (anchorIndex = text.Slice (searchIndex, endIndex - searchIndex).IndexOfAny (AddrspecAnchor, SchemeAnchor, HostAnchor)) != -1) {
				List<AnchoredPattern> list;

				anchorIndex += searchIndex;
				searchIndex = anchorIndex + 1;

				switch (text[anchorIndex]) {
				case AddrspecAnchor: list = addrspecPatterns; break;
				case SchemeAnchor: list = schemePatterns; break;
				default: list = hostPatterns; break;
				}

				for (int i = 0; i < list.Count; i++) {
					var url = list[i].Url;
					int index = anchorIndex - list[i].AnchorOffset;

					if (index < startIndex || index + url.Pattern.Length > endIndex || !IsMatch (url.Pattern, text, index))
						continue;

					if (TryMatch (url, text, startIndex, index, endIndex, out match))
						return true;
				}
			}

			match = null;

			return false;
		}

		static bool TryMatch (UrlPattern url, ReadOnlySpan<char> text, int startIndex, int index, int endIndex, [NotNullWhen (true)] out UrlMatch? match)
		{
			GetIndexDelegate getEndIndex;

			switch (url.Type) {
			case UrlPatternType.Addrspec:
				getEndIndex = GetAddrspecEndIndex;
				break;
			case UrlPatternType.MailTo:
				getEndIndex = GetMailToEndIndex;
				break;
			case UrlPatternType.File:
				getEndIndex = GetFileEndIndex;
				break;
			case UrlPatternType.News:
				getEndIndex = GetNewsEndIndex;
				break;
			default:
				getEndIndex = GetWebEndIndex;
				break;
			}

			match = new UrlMatch (url.Pattern, url.Prefix) { StartIndex = index };

			if ((url.Type != UrlPatternType.Addrspec || GetAddrspecStartIndex (match, text, startIndex, index, endIndex)) &&
				getEndIndex (match, text, startIndex, index, endIndex))
				return true;

			match = null;

			return false;
		}

		static char GetClosingBrace (UrlMatch match, ReadOnlySpan<char> text, int startIndex)
		{
			if (match.StartIndex == startIndex)
				return '\0';

			switch (text[match.StartIndex - 1]) {
			case '(': return ')';
			case '{': return '}';
			case '[': return ']';
			case '<': return '>';
			case '|': return '|';
			default: return '\0';
			}
		}

		static bool IsDigit (char c)
		{
			return c >= '0' && c <= '9';
		}

		static bool IsLetterOrDigit (char c)
		{
			return (c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z') || IsDigit (c);
		}

		// Non-ASCII characters are allowed in order to support IRIs and internationalized addresses, but whitespace
		// (e.g. NBSP or U+2028), control characters, and invisible formatting characters (e.g. bidi overrides or
		// zero-width spaces) are never considered part of a URL since they can be used to disguise the link target.
		static bool IsNonAsciiUrlSafe (char c)
		{
			if (char.IsWhiteSpace (c) || char.IsControl (c))
				return false;

			return char.GetUnicodeCategory (c) != UnicodeCategory.Format;
		}

		static bool IsUrlSafe (char c)
		{
			if (c >= 128)
				return IsNonAsciiUrlSafe (c);

			return IsLetterOrDigit (c) || UrlSafeCharacters.IndexOf (c) != -1;
		}

		static bool IsAtom (char c)
		{
			if (c >= 128)
				return IsNonAsciiUrlSafe (c);

			return IsLetterOrDigit (c) || AtomCharacters.IndexOf (c) != -1;
		}

		static bool IsDomain (char c)
		{
			if (c >= 128)
				return IsNonAsciiUrlSafe (c);

			return IsLetterOrDigit (c) || c == '-';
		}

		static bool SkipAtom (ReadOnlySpan<char> text, int endIndex, ref int index)
		{
			int startIndex = index;

			while (index < endIndex && IsAtom (text[index]))
				index++;

			return index > startIndex;
		}

		static bool SkipAtomBackwards (ReadOnlySpan<char> text, int startIndex, ref int index)
		{
			if (!IsAtom (text[index]))
				return false;

			while (index > startIndex && IsAtom (text[index - 1]))
				index--;

			return true;
		}

		static bool IsSubDomainStart (char c)
		{
			return IsDomain (c) && c != '-';
		}

		// Note: The caller is responsible for verifying that the first character is a valid sub-domain start character.
		static bool SkipSubDomain (ReadOnlySpan<char> text, int endIndex, ref int index)
		{
			int startIndex = index++;

			// Note: Stop 1 char beyond the maximum label length so that we can detect (and reject) labels that are too long.
			while (index < endIndex && index - startIndex <= MaxLabelLength && IsDomain (text[index]))
				index++;

			return index - startIndex <= MaxLabelLength;
		}

		static bool SkipDomain (ReadOnlySpan<char> text, int endIndex, ref int index)
		{
			return SkipDomain (text, endIndex, index, ref index);
		}

		// Note: domainStartIndex may be less than index if a portion of the domain has already been consumed (e.g. "www.")
		// so that it is counted toward the maximum domain length.
		static bool SkipDomain (ReadOnlySpan<char> text, int endIndex, int domainStartIndex, ref int index)
		{
			// Note: Limit how far forward we scan the domain. We allow scanning 1 char beyond the maximum domain length so
			// that we can detect (and reject) domains that are too long.
			int domainEndIndex = Math.Min (endIndex, domainStartIndex + MaxDomainLength + 1);

			if (index >= domainEndIndex || !IsSubDomainStart (text[index]) || !SkipSubDomain (text, domainEndIndex, ref index))
				return false;

			while (index < domainEndIndex && text[index] == '.') {
				int subdomain = index++;

				if (index == domainEndIndex) {
					// Check if the domain continues beyond the maximum length.
					if (index < endIndex && IsSubDomainStart (text[index]))
						return false;

					index = subdomain;
					break;
				}

				if (!IsSubDomainStart (text[index])) {
					index = subdomain;
					break;
				}

				if (!SkipSubDomain (text, domainEndIndex, ref index))
					return false;
			}

			return index - domainStartIndex <= MaxDomainLength;
		}

		static bool SkipQuoted (ReadOnlySpan<char> text, int endIndex, ref int index)
		{
			bool escaped = false;

			// skip over leading '"'
			index++;

			while (index < endIndex) {
				if (text[index] == '\\') {
					escaped = !escaped;
				} else if (!escaped) {
					if (text[index] == '"')
						break;
				} else {
					escaped = false;
				}

				index++;
			}

			if (index >= endIndex || text[index] != '"')
				return false;

			index++;

			return true;
		}

		static bool SkipQuotedBackwards (ReadOnlySpan<char> text, int startIndex, ref int index)
		{
			// skip over end quote
			index--;

			while (index >= startIndex) {
				if (text[index] == '"') {
					if (index == startIndex || text[index - 1] != '\\')
						break;
				}

				index--;
			}

			if (index < startIndex || text[index] != '"')
				return false;

			return true;
		}

		static bool SkipWord (ReadOnlySpan<char> text, int endIndex, ref int index)
		{
			if (text[index] == '"')
				return SkipQuoted (text, endIndex, ref index);

			return SkipAtom (text, endIndex, ref index);
		}

		static bool SkipWordBackwards (ReadOnlySpan<char> text, int startIndex, ref int index)
		{
			if (text[index] == '"')
				return SkipQuotedBackwards (text, startIndex, ref index);

			return SkipAtomBackwards (text, startIndex, ref index);
		}

		static bool SkipIPv4Literal (ReadOnlySpan<char> text, int endIndex, ref int index, bool allowLeadingZeros = true)
		{
			int groups = 0;

			while (index < endIndex && groups < 4) {
				int startIndex = index;
				int value = 0;

				// Note: Stop after 4 digits; any more than 3 digits is invalid anyway.
				while (index < endIndex && index - startIndex < 4 && text[index] >= '0' && text[index] <= '9') {
					value = (value * 10) + (text[index] - '0');
					index++;
				}

				if (index == startIndex || index - startIndex > 3 || value > 255)
					return false;

				// URI dec-octets (rfc3986) exclude leading zeros, unlike SMTP's Snum.
				if (!allowLeadingZeros && index - startIndex > 1 && text[startIndex] == '0')
					return false;

				groups++;

				if (groups < 4) {
					if (index >= endIndex || text[index] != '.')
						return false;

					index++;
				}
			}

			return groups == 4;
		}

		static bool IsHexDigit (char c)
		{
			return (c >= 'A' && c <= 'F') || (c >= 'a' && c <= 'f') || (c >= '0' && c <= '9');
		}

		static bool IsIPv6 (ReadOnlySpan<char> text, int startIndex)
		{
			int index = startIndex;

			if (text[index] != 'I' && text[index] != 'i')
				return false;

			index++;

			if (text[index] != 'P' && text[index] != 'p')
				return false;

			index++;

			if (text[index] != 'V' && text[index] != 'v')
				return false;

			index++;

			return text[index] == '6' && text[index + 1] == ':';
		}

		// This needs to handle the following forms:
		//
		// IPv6-addr = IPv6-full / IPv6-comp / IPv6v4-full / IPv6v4-comp
		// IPv6-hex  = 1*4HEXDIG
		// IPv6-full = IPv6-hex 7(":" IPv6-hex)
		// IPv6-comp = [IPv6-hex *5(":" IPv6-hex)] "::" [IPv6-hex *5(":" IPv6-hex)]
		//             ; The "::" represents at least 2 16-bit groups of zeros
		//             ; No more than 6 groups in addition to the "::" may be
		//             ; present
		// IPv6v4-full = IPv6-hex 5(":" IPv6-hex) ":" IPv4-address-literal
		// IPv6v4-comp = [IPv6-hex *3(":" IPv6-hex)] "::"
		//               [IPv6-hex *3(":" IPv6-hex) ":"] IPv4-address-literal
		//             ; The "::" represents at least 2 16-bit groups of zeros
		//             ; No more than 4 groups in addition to the "::" and
		//             ; IPv4-address-literal may be present
		// SMTP (rfc5321, section 4.1.3) requires "::" to replace at least two groups; URI hosts
		// (rfc3986, section 3.2.2) allow one. Count groups, not colons, to reject empty single-colon groups.
		static bool SkipIPv6Literal (ReadOnlySpan<char> text, int endIndex, ref int index, bool smtp)
		{
			bool compact = false;
			int groups = 0;

			if (index < endIndex && text[index] == ':') {
				if (endIndex - index < 2 || text[index + 1] != ':')
					return false;

				index += 2;
				compact = true;
			}

			while (index < endIndex && text[index] != ']') {
				int startIndex = index;

				if (groups == 8)
					return false;

				// Note: Stop after 5 hex digits; any more than 4 hex digits is invalid anyway.
				while (index < endIndex && index - startIndex < 5 && IsHexDigit (text[index]))
					index++;

				int count = index - startIndex;
				if (count == 0 || count > 4)
					return false;

				if (index < endIndex && text[index] == '.') {
					// The IPv4 tail occupies two groups and must end the address.
					index = startIndex;

					if (groups > 6 || !SkipIPv4Literal (text, endIndex, ref index, smtp))
						return false;

					groups += 2;
					break;
				}

				groups++;

				if (index >= endIndex || text[index] != ':')
					break;

				index++;

				if (index < endIndex && text[index] == ':') {
					if (compact)
						return false;

					compact = true;
					index++;
				} else if (index >= endIndex || !IsHexDigit (text[index])) {
					return false;
				}
			}

			return compact ? groups <= (smtp ? 6 : 7) : groups == 8;
		}

		// Require at least two labels and an alphabetic TLD or a validated IDNA A-label to avoid linking "foo@bar".
		static bool IsFullyQualifiedDomain (ReadOnlySpan<char> text, int startIndex, int endIndex)
		{
			int index = endIndex;
			bool letters = true;

			while (index > startIndex && text[index - 1] != '.') {
				if (!char.IsLetter (text[index - 1]))
					letters = false;

				index--;
			}

			int length = endIndex - index;
			if (index == startIndex || length < 2)
				return false;

			if (letters)
				return true;

			if (length <= 4 || length > MaxLabelLength || (text[index] != 'x' && text[index] != 'X') ||
				(text[index + 1] != 'n' && text[index + 1] != 'N') || text[index + 2] != '-' || text[index + 3] != '-')
				return false;

			// The IDNA provider leaves invalid input unchanged. Require a decode and canonical round-trip;
			// merely recognizing "xn--" would accept fake A-labels. Only allocate for this bounded label.
			var idn = MailboxAddress.IdnMapping;
			var label = text.Slice (index, length).ToString ();
			var unicode = idn.Decode (label);

			return !string.Equals (label, unicode, StringComparison.OrdinalIgnoreCase) &&
				string.Equals (label, idn.Encode (unicode), StringComparison.OrdinalIgnoreCase);
		}

		static bool GetAddrspecStartIndex (UrlMatch match, ReadOnlySpan<char> text, int startIndex, int matchIndex, int endIndex)
		{
			int index = matchIndex - 1;

			if (matchIndex == startIndex)
				return false;

			// Note: Limit how far back we scan so that the cost of each candidate is bounded. We allow scanning 1 char beyond
			// the maximum local-part length so that we can detect (and reject) local-parts that are too long.
			int minIndex = Math.Max (startIndex, matchIndex - (MaxLocalPartLength + 1));

			do {
				if (!SkipWordBackwards (text, minIndex, ref index))
					return false;

				if (index == minIndex)
					break;

				if (text[index - 1] != '.')
					break;

				index -= 2;

				if (index < minIndex)
					return false;
			} while (true);

			if (matchIndex - index > MaxLocalPartLength)
				return false;

			match.StartIndex = index;

			return true;
		}

		static bool GetAddrspecEndIndex (UrlMatch match, ReadOnlySpan<char> text, int startIndex, int matchIndex, int endIndex)
		{
			int index = matchIndex + 1;

			if (index == endIndex)
				return false;

			if (text[index] != '[') {
				// domain
				int domainIndex = index;

				if (!SkipDomain (text, endIndex, ref index))
					return false;

				// Note: To reduce false positives (e.g. "foo@bar"), require bare addresses to have a fully-qualified domain.
				if (!IsFullyQualifiedDomain (text, domainIndex, index))
					return false;

				match.EndIndex = index;

				return true;
			}

			// address literal
			index++;

			// Both "1.2.3.4]" and "IPv6:::]" need exactly eight remaining characters, including ']'.
			if (endIndex - index < 8)
				return false;
			
			if (IsIPv6 (text, index)) {
				index += "IPv6:".Length;
				if (!SkipIPv6Literal (text, endIndex, ref index, true))
					return false;
			} else {
				if (!SkipIPv4Literal (text, endIndex, ref index))
					return false;
			}

			if (index >= endIndex || text[index++] != ']')
				return false;

			match.EndIndex = index;

			return true;
		}

		static bool IsTrailingPunctuation (char c)
		{
			switch (c) {
			case '.': case ',': case ':': case ';': case '!': case '?': case '\'': case '"': case '*':
				return true;
			default:
				return false;
			}
		}

		// Trailing punctuation is far more likely to belong to the surrounding prose than to the URL (e.g. "See
		// http://example.com/path." or "(see http://example.com/path)"), so strip it from the end of the URL. Closing
		// brackets are only stripped if they are unbalanced within the URL so that links such as
		// http://en.wikipedia.org/wiki/Foo_(bar) remain intact.
		static void TrimTrailingPunctuation (ReadOnlySpan<char> text, int startIndex, ref int index)
		{
			int parens = 0, brackets = 0, braces = 0;

			for (int i = startIndex; i < index; i++) {
				switch (text[i]) {
				case '(': parens++; break;
				case ')': parens--; break;
				case '[': brackets++; break;
				case ']': brackets--; break;
				case '{': braces++; break;
				case '}': braces--; break;
				}
			}

			while (index > startIndex) {
				char c = text[index - 1];

				if (IsTrailingPunctuation (c)) {
					index--;
				} else if (c == ')' && parens < 0) {
					parens++;
					index--;
				} else if (c == ']' && brackets < 0) {
					brackets++;
					index--;
				} else if (c == '}' && braces < 0) {
					braces++;
					index--;
				} else {
					break;
				}
			}
		}

		static bool IsEnclosingDelimiter (char c, char close, ref int depth)
		{
			if (c == close) {
				if (depth == 0)
					return true;

				depth--;
			} else {
				switch (c) {
				case '(' when close == ')':
				case '[' when close == ']':
				case '{' when close == '}':
					depth++;
					break;
				}
			}

			return false;
		}

		static void SkipUrlSuffix (ReadOnlySpan<char> text, int endIndex, char close, ref int index)
		{
			int depth = 0;

			// A matching inner pair belongs to the URL, not to its enclosing prose. This needs only
			// a depth counter for the outer delimiter; trailing unmatched closers are trimmed separately.
			while (index < endIndex && IsUrlSafe (text[index]) && !IsEnclosingDelimiter (text[index], close, ref depth))
				index++;
		}

		static bool GetFileEndIndex (UrlMatch match, ReadOnlySpan<char> text, int startIndex, int matchIndex, int endIndex)
		{
			char close = GetClosingBrace (match, text, startIndex);
			int index = matchIndex + match.Pattern.Length;

			SkipUrlSuffix (text, endIndex, close, ref index);

			TrimTrailingPunctuation (text, matchIndex + match.Pattern.Length, ref index);

			match.EndIndex = index;

			return index > matchIndex + match.Pattern.Length;
		}

		static bool SkipAddrspec (ReadOnlySpan<char> text, int endIndex, ref int index)
		{
			// Note: Limit how far forward we scan the local-part so that the cost of each candidate is bounded. We allow
			// scanning 1 char beyond the maximum local-part length so that we can detect (and reject) local-parts that
			// are too long.
			int localPartEndIndex = Math.Min (endIndex, index + MaxLocalPartLength + 1);
			int localPartStartIndex = index;

			if (!SkipWord (text, localPartEndIndex, ref index) || index >= localPartEndIndex)
				return false;

			while (text[index] == '.') {
				index++;

				if (index >= localPartEndIndex)
					return false;

				if (!SkipWord (text, localPartEndIndex, ref index))
					return false;

				if (index >= localPartEndIndex)
					return false;
			}

			if (index - localPartStartIndex > MaxLocalPartLength)
				return false;

			if (index + 1 >= endIndex || text[index++] != '@')
				return false;

			if (text[index] != '[') {
				// domain
				if (!SkipDomain (text, endIndex, ref index))
					return false;
			} else {
				// address literal
				index++;

				// Include the closing ']' in the minimum, allowing the literal to end at the scan boundary.
				if (endIndex - index < 8)
					return false;

				if (IsIPv6 (text, index)) {
					index += "IPv6:".Length;
					if (!SkipIPv6Literal (text, endIndex, ref index, true))
						return false;
				} else {
					if (!SkipIPv4Literal (text, endIndex, ref index))
						return false;
				}

				if (index >= endIndex || text[index++] != ']')
					return false;
			}

			return true;
		}

		static bool GetMailToEndIndex (UrlMatch match, ReadOnlySpan<char> text, int startIndex, int matchIndex, int endIndex)
		{
			char close = GetClosingBrace (match, text, startIndex);
			int contentIndex = matchIndex + match.Pattern.Length;
			int index = contentIndex;

			if (contentIndex >= endIndex)
				return false;

			if (!SkipAddrspec (text, endIndex, ref index))
				index = contentIndex;

			if (index < endIndex && text[index] == '?') {
				int queryIndex = index;

				SkipUrlSuffix (text, endIndex, close, ref index);

				TrimTrailingPunctuation (text, queryIndex, ref index);
			}

			match.EndIndex = index;

			return index > contentIndex;
		}

		static bool IsNewsGroupChar (char c)
		{
			return IsLetterOrDigit (c) || c == '+' || c == '-' || c == '_';
		}

		static int ScanNewsIdDotAtom (ReadOnlySpan<char> text, int index, int endIndex)
		{
			bool needAtomChar = true;
			int atomEnd = index;

			while (index < endIndex) {
				char c = text[index++];

				if (c == '%') {
					if (endIndex - index < 2 || !IsHexDigit (text[index]) || !IsHexDigit (text[index + 1]))
						break;

					c = (char) ((Uri.FromHex (text[index]) << 4) | Uri.FromHex (text[index + 1]));
					index += 2;

					if (c != '.' && (c >= 128 || !IsAtom (c)))
						break;
				} else if (!IsNewsGroupChar (c) && ".$!&'*=~".IndexOf (c) == -1) {
					break;
				}

				if (c == '.') {
					if (needAtomChar)
						break;

					// Don't include a trailing dot or cross an empty component.
					needAtomChar = true;
				} else {
					needAtomChar = false;
					atomEnd = index;
				}
			}

			return atomEnd;
		}

		static bool GetNewsEndIndex (UrlMatch match, ReadOnlySpan<char> text, int startIndex, int matchIndex, int endIndex)
		{
			int index = matchIndex + match.Pattern.Length;

			// RFC 5538: a literal '@' distinguishes an article from a newsgroup.
			int at = ScanNewsIdDotAtom (text, index, endIndex);

			if (at > index && at < endIndex && text[at] == '@') {
				int right = at + 1;
				int end = ScanNewsIdDotAtom (text, right, endIndex);

				TrimTrailingPunctuation (text, right, ref end);

				if (end == right || (end < endIndex && text[end] == '@'))
					return false;

				match.EndIndex = end;
				return true;
			}

			if (index == endIndex || !IsNewsGroupChar (text[index]))
				return false;

			do {
				while (index < endIndex && IsNewsGroupChar (text[index]))
					index++;

				if (endIndex - index < 2 || text[index] != '.' || !IsNewsGroupChar (text[index + 1]))
					break;

				index++;
			} while (true);

			match.EndIndex = index;
			return true;
		}

		static void SkipUserInfo (ReadOnlySpan<char> text, int endIndex, char close, ref int index)
		{
			int depth = 0, cursor = index;

			// rfc3986, section 3.2.1: userinfo = *(unreserved / pct-encoded / sub-delims / ":").
			// Only called for "://" patterns: the next such candidate contains '/', which stops this
			// lookahead. In particular, never rescan an unbounded run of implied hosts or "sip:" prefixes.
			while (cursor < endIndex) {
				char c = text[cursor];

				if (c == '@') {
					index = cursor + 1;
					return;
				}

				if (IsEnclosingDelimiter (c, close, ref depth))
					return;

				if (c == '%') {
					if (endIndex - cursor < 3 || !IsHexDigit (text[cursor + 1]) || !IsHexDigit (text[cursor + 2]))
						return;

					cursor += 3;
				} else if ((c >= 128 && IsNonAsciiUrlSafe (c)) || IsLetterOrDigit (c) || "-._~!$&'()*+,;=:".IndexOf (c) != -1) {
					cursor++;
				} else {
					return;
				}
			}
		}

		static bool GetWebEndIndex (UrlMatch match, ReadOnlySpan<char> text, int startIndex, int matchIndex, int endIndex)
		{
			char close = GetClosingBrace (match, text, startIndex);
			int index = matchIndex + match.Pattern.Length;
			bool authority = match.Pattern.EndsWith ("://", StringComparison.Ordinal);

			if (authority)
				SkipUserInfo (text, endIndex, close, ref index);

			// Note: For patterns such as "www." and "ftp.", the pattern is part of the hostname.
			int hostIndex = match.Pattern[match.Pattern.Length - 1] == '.' ? matchIndex : index;

			if (index >= endIndex)
				return false;

			if (authority && text[index] == '[') {
				index++;

				if (!SkipIPv6Literal (text, endIndex, ref index, false) || index >= endIndex || text[index++] != ']')
					return false;
			} else if (!SkipDomain (text, endIndex, hostIndex, ref index)) {
				return false;
			}

			// check for a port
			if (index + 1 < endIndex && text[index] == ':' && IsDigit (text[index + 1])) {
				index += 2;

				while (index < endIndex && IsDigit (text[index]))
					index++;
			}

			// Query and fragment data use pchar / "/" / "?" (rfc3986, sections 3.4-3.5), not
			// letter/digit-prefixed parameters. Keep an empty '#', but still trim prose punctuation.
			if (index < endIndex && (text[index] == '/' || text[index] == '?' || text[index] == '#')) {
				int pathIndex = index;

				SkipUrlSuffix (text, endIndex, close, ref index);
				TrimTrailingPunctuation (text, pathIndex, ref index);
			}

			match.EndIndex = index;

			return true;
		}
	}
}
