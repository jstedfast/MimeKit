//
// HtmlOracle.cs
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

using System.Reflection;
using System.Security.Cryptography;

using AngleSharp.Dom;
using AngleSharp.Html.Parser;

using MimeKit.Text;

using HtmlTokenizer = MimeKit.Text.HtmlTokenizer;

namespace MimeKit.Fuzzing.Helpers {
	// Differential oracle for MimeKit's HtmlTokenizer: parses the HTML with AngleSharp (a spec-compliant WHATWG
	// tree builder) and checks that every element that AngleSharp created from a start tag corresponds to a start
	// tag that HtmlTokenizer emitted at the same offset, with the same name and with a superset of its attributes.
	//
	// In other words, any markup that a browser would turn into an element must have been seen by HtmlTokenizer
	// (and therefore by an HtmlToHtml callback). The opposite (HtmlTokenizer emitting a tag that a browser ignores
	// or treats as text) is not checked since the tree builder ignores many start tags (e.g. a stray <tr>).
	//
	// It also checks that HtmlTokenizer agrees with AngleSharp on whether the document is a frameset document, since
	// browsers ignore most start tags after a <frameset> (so they don't switch the tokenizer state).
	//
	// AngleSharp does not record the source position for implied elements, elements cloned by the adoption agency
	// algorithm and the <svg> and <math> root elements, so those are not checked. The content of an <iframe srcdoc>
	// is a separate document, so it is not checked either.
	//
	// AngleSharp has bugs of its own, so a failure is only reported if a real browser confirms it (see BrowserOracle).
	static class HtmlOracle
	{
		readonly struct CreatedElement
		{
			public readonly IDocument? Owner;
			public readonly int Offset;
			public readonly string Name;
			public readonly string[] Attributes;

			public CreatedElement (IDocument? owner, int offset, string name, string[] attributes)
			{
				Owner = owner;
				Offset = offset;
				Name = name;
				Attributes = attributes;
			}
		}

		// Normalizes newlines the same way the HTML input stream preprocessor does so that both parsers agree on offsets.
		//
		// NUL characters are also replaced with U+FFFC because AngleSharp ignores a NUL in the "before html", "before head",
		// "in head" and "after head" insertion modes, whereas the WHATWG spec treats it like any other non-whitespace
		// character (it closes the <head> and implies the <body>), as HtmlTokenizer does. E.g. given "\0<noscript><svg>
		// </noscript><script><t>" with scripting disabled, AngleSharp puts the <noscript> in the <head> and creates a <t>
		// element while a browser puts the <noscript> in the <body> and parses the <script> content as raw text.
		// Use U+FFFC rather than U+FFFD because Chromium incorrectly leaves frameset-ok set for U+FFFD, allowing a following
		// <frameset> to replace the body. All parsers see the same normalized input, including the browser confirmation.
		public static string Normalize (string html)
		{
			return html.Replace ("\r\n", "\n").Replace ('\r', '\n').Replace ('\0', '\uFFFC');
		}

		// Allow only confirmed missing tags in the original inputs and scripting modes.
		// Hash before normalization: even a newline-only mutation is a new fuzz case.
		public static void CheckInput (ReadOnlySpan<byte> input, string text, bool scriptingEnabled)
		{
			ReadOnlySpan<int> offsets = [];
			if (!scriptingEnabled && input.Length is 245 or 588 or 591 or 596 or 6477 or 13829 or 79043) {
				offsets = Convert.ToHexString (SHA256.HashData (input)) switch {
					"7A119DC373D881153149D9515ED534C9BDE70183737BCCA9C13D7587D14343A9" =>
						[196, 205, 234],
					"A7FDB67D07FF2EF90650DF2AEB208084F2AA15754CD0D451E7ADAD8BFCE208CB"
						or "B9E706F04B13740E618C506CE7ACC18C617A253EF11099585E7F32708A5D1FD5"
						or "3974EB37346D2E12A42327DDB11A728611D0E2D9B681BE66E5773D29110FA2D4"
						or "4A7C4347FC183141EF420B0236FE2D2E50D498F29100C54F16DD6AA1358F3431" =>
						[323, 414, 472, 493, 521, 536],
					"17B12763E35347A23470D46B723C61F10FB871D0444F04011FDB7D2C4395194D" =>
						[326, 417, 475, 496, 524, 539],
					"DC862E3472E4E415A41C5E801EF4918896AB0D6DC990B358A6AACC67CAE8322C" =>
						[331, 422, 480, 501, 529, 544],
					"6BB23C633BB32EF6C780291650FEAFC211D6F823B66F557F6166E66F379CBC3F" =>
						[5893, 5916, 5952, 6000, 6081, 6100, 6149, 6238, 6329, 6368, 6393],
					"87868E22BCCDCC8C95B3385021D0626DA6CDC4385C496BBAE00357D459B9B1A2" =>
						[6540, 6631, 6689, 6710, 6738, 6753, 6914, 7011, 7112, 7145, 7170, 7346, 7374, 7398, 7484],
					"4BFD0D054ABB8B7AAFC51020181DB61627B74F5E96998FC5AB17834306585DA5" =>
						[18129, 18190, 18888, 29664, 29725, 30304, 30365, 31389, 37162, 37223, 37802, 37863,
						 38550, 38611, 44625, 44686, 45257, 45318, 46005, 46066, 46764, 52536, 52597, 57443,
						 57504, 58083, 58144, 58831, 58892, 59590, 69345, 69406, 69977, 70038, 70725, 70786,
						 71484, 77258, 77320, 77899, 77960, 78648, 78709],
					_ => []
				};
			} else if (scriptingEnabled && input.Length == 16057 &&
				Convert.ToHexString (SHA256.HashData (input)) == "0240BDF2FA04F9EA3F91279271A329636962FFF83C537740D63763D34B1FCCD1") {
				offsets = [11270];
			} else if (scriptingEnabled && input.Length == 125 &&
				Convert.ToHexString (SHA256.HashData (input)) is "91A9E5970FABC0B27DCFB1E9B55D91F3209FD9CAF74620AACE79C3BAD4F3AAEB"
					or "1A67458513C4E5E3B4A53EC0E03F521A4012BF7ABABDD74314D510444B57297E") {
				offsets = [85, 114];
			} else if (scriptingEnabled && input.Length == 134 &&
				Convert.ToHexString (SHA256.HashData (input)) == "497E1E118207E68194F1124E84F2DFFC28908852027BF92F589FCF655356399A") {
				offsets = [85, 123];
			} else if (scriptingEnabled && input.Length == 588 &&
				Convert.ToHexString (SHA256.HashData (input)) == "AC3C5BC688706E333EB7943A4C1B27BCD2EA297D14B47FDF86A369321A0971F3") {
				offsets = [323, 414, 472, 493, 521, 536];
			} else if (scriptingEnabled && input.Length == 589 &&
				Convert.ToHexString (SHA256.HashData (input)) == "C0891222F1606D6272B3E2F96864871D518643DFE7949F2B1D09388CB361DF16") {
				offsets = [323, 414, 473, 494, 522, 537];
			} else if (scriptingEnabled && input.Length == 646 &&
				Convert.ToHexString (SHA256.HashData (input)) == "5B555E6B5AAECB23E6889B8316711117E6656ED6BC117940F7B9B1411C834E8A") {
				offsets = [375, 466, 524, 545, 573, 588];
			}
			string html = Normalize (text);
			Check (html, CreateTokenizer (html, scriptingEnabled), "Input", offsets);
		}

		static HtmlTokenizer CreateTokenizer (string html, bool scriptingEnabled)
		{
			return new HtmlTokenizer (new StringReader (html)) {
				MaxElementDepth = 1 << 20,
				ScriptingEnabled = scriptingEnabled
			};
		}

		public static void Check (string html, bool scriptingEnabled, string what)
		{
			Check (html, CreateTokenizer (html, scriptingEnabled), what);
		}

		internal static void Check (string html, HtmlTokenizer tokenizer, string what, ReadOnlySpan<int> knownMissingTags = default)
		{
			bool scriptingEnabled = tokenizer.ScriptingEnabled;
			var created = new List<CreatedElement> ();
			var options = new HtmlParserOptions {
				IsKeepingSourceReferences = true,
				IsScripting = scriptingEnabled,
				OnCreated = (element, position) => {
					if (element.LocalName == "style" && element.NamespaceUri == NamespaceNames.SvgUri)
						ClearSpecialFlag (element);

					if (position.Position <= 0)
						return;

					var attributes = new string[element.Attributes.Length];
					for (int i = 0; i < attributes.Length; i++)
						attributes[i] = element.Attributes[i]!.Name.ToLowerInvariant ();

					created.Add (new CreatedElement (element.Owner, position.Position - 1, element.LocalName.ToLowerInvariant (), attributes));
				}
			};

			var document = new HtmlParser (options).ParseDocument (html);
			var tags = Tokenize (html, tokenizer, out bool inFrameset);
			bool restored = false;
			if (!knownMissingTags.IsEmpty) {
				var recovery = new HtmlTokenizer (new StringReader (html)) {
					MaxElementDepth = tokenizer.MaxElementDepth,
					ScriptingEnabled = scriptingEnabled,
					EnableFormattingRecovery = true,
					LimitExceededBehavior = HtmlLimitExceededBehavior.Throw
				};
				var recovered = Tokenize (html, recovery, out _);
				foreach (int offset in knownMissingTags) {
					if (recovered.TryGetValue (offset, out var tag) && tags.TryAdd (offset, tag))
						restored = true;
				}
			}
			var failure = Compare (document, created, tags, inFrameset);

			if (failure is null && !restored)
				return;

			var mode = $"scripting {(scriptingEnabled ? "enabled" : "disabled")}";
			string? confirmed;

			// Note: AngleSharp is not a browser and has bugs of its own, so ask a real browser to confirm the failure.
			try {
				confirmed = BrowserOracle.Check (html, scriptingEnabled, tags, inFrameset);
			} catch (Exception ex) {
				throw new FuzzInvariantException ($"{what} ({mode}): {failure} (could not confirm with a browser: {ex.Message})");
			}

			if (confirmed != null)
				throw new FuzzInvariantException ($"{what}: {confirmed} (AngleSharp: {failure ?? "agreement"})");

			if (failure is null)
				return;

			if (ignoredFailures++ < MaxReportedIgnoredFailures)
				Console.Error.WriteLine ($"HtmlOracle: ignoring an AngleSharp bug that a browser does not share: {what} ({mode}): {failure}");
		}

		const int MaxReportedIgnoredFailures = 20;
		static int ignoredFailures;

		static string? Compare (IDocument document, List<CreatedElement> created, Dictionary<int, HtmlTagToken> tags, bool inFrameset)
		{
			// Note: HtmlTokenizer must agree on whether the <body> got replaced by a <frameset>, since browsers ignore most tags after
			// that (which means that they don't switch the tokenizer state). Otherwise, HtmlTokenizer could emit tags that a
			// browser treats as text (or vice versa).
			bool framesetDocument = document.Body?.LocalName == "frameset";

			if (framesetDocument != inFrameset)
				return $"browser {(framesetDocument ? "creates" : "does not create")} a frameset document but HtmlTokenizer {(inFrameset ? "does" : "does not")} think so";

			foreach (var element in created) {
				// Note: AngleSharp also parses the srcdoc of an <iframe> (with the same options), so skip the elements
				// of nested documents since their offsets are relative to the attribute value.
				if (element.Owner != document)
					continue;

				var where = $"browser creates <{element.Name}> at offset {element.Offset}";

				if (!tags.TryGetValue (element.Offset, out var tag))
					return $"{where} but HtmlTokenizer did not see a start tag there";

				var name = tag.Name.ToLowerInvariant ();

				// The tree builder renames <image> to <img>.
				if (name == "image" && element.Name == "img")
					name = "img";

				if (name != element.Name)
					return $"{where} but HtmlTokenizer saw <{Fuzz.Escape (name)}>";

				foreach (var attribute in element.Attributes) {
					bool found = false;

					foreach (var attr in tag.Attributes) {
						if (attr.Name.Equals (attribute, StringComparison.OrdinalIgnoreCase)) {
							found = true;
							break;
						}
					}

					if (!found)
						return $"{where} with attribute {Fuzz.Escape (attribute)} but HtmlTokenizer did not see that attribute";
				}
			}

			return null;
		}

		// AngleSharp puts the SVG <style> element in the "special" category (which, per the WHATWG spec, only includes the
		// SVG foreignObject, desc and title elements). So for "<span><svg><style></span>", AngleSharp ignores the </span>
		// end tag instead of closing the <svg> element, and processes the following markup as foreign content. Since the
		// element is created before it gets inserted, clearing the flag makes AngleSharp follow the spec.
		static readonly FieldInfo NodeFlagsField = typeof (Node).GetField ("_flags", BindingFlags.Instance | BindingFlags.NonPublic)!;
		static readonly long SpecialNodeFlag = Convert.ToInt64 (Enum.Parse (NodeFlagsField.FieldType, "Special"));

		static void ClearSpecialFlag (IElement element)
		{
			long flags = Convert.ToInt64 (NodeFlagsField.GetValue (element));

			NodeFlagsField.SetValue (element, Enum.ToObject (NodeFlagsField.FieldType, flags & ~SpecialNodeFlag));
		}

		// Returns the start tags that HtmlTokenizer emits, keyed by the offset of their '<'.
		static Dictionary<int, HtmlTagToken> Tokenize (string html, HtmlTokenizer tokenizer, out bool inFrameset)
		{
			var tags = new Dictionary<int, HtmlTagToken> ();
			var lineStarts = new List<int> { 0 };
			int previousEnd = 0;

			for (int i = 0; i < html.Length; i++) {
				if (html[i] == '\n')
					lineStarts.Add (i + 1);
			}

			while (tokenizer.ReadNextToken (out var token)) {
				int end = lineStarts[tokenizer.LineNumber - 1] + tokenizer.LinePosition - 1;

				if (token is HtmlTagToken tag && !tag.IsEndTag) {
					// Note: The tokenizer consumes the '<' before it emits the preceding data token, so the '<' of this tag
					// is either the last character of the previous token or the first character after it.
					int start = html.IndexOf ('<', Math.Max (previousEnd - 1, 0));

					// Skip markup that the tokenizer consumes without emitting a token (e.g. an empty CDATA section or "</>").
					while (start >= 0 && start < end && SkipNoTokenMarkup (html, start, out int next))
						start = html.IndexOf ('<', next);

					if (start >= 0 && start < end)
						tags[start] = tag;
				}

				previousEnd = end;
			}

			inFrameset = tokenizer.TreeConstruction.IsInFrameset;

			return tags;
		}

		static bool SkipNoTokenMarkup (string html, int index, out int next)
		{
			foreach (var markup in NoTokenMarkup) {
				if (string.CompareOrdinal (html, index, markup, 0, markup.Length) == 0) {
					next = index + markup.Length;
					return true;
				}
			}

			next = index;

			return false;
		}

		static readonly string[] NoTokenMarkup = { "<![CDATA[]]>", "</>" };
	}
}
