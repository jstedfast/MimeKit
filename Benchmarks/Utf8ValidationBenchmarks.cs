//
// Utf8ValidationBenchmarks.cs
//
// Author: Jeffrey Stedfast <jestedfa@microsoft.com>
//
// Copyright (c) 2026 .NET Foundation and Contributors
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
using System.Linq;
using System.Text;

using BenchmarkDotNet.Attributes;

using MimeKit.Utils;

namespace Benchmarks {
	[MemoryDiagnoser]
	public class Utf8ValidationBenchmarks
	{
		byte[] data;

		[Params ("Ascii", "Latin", "Cjk", "Emoji", "Mixed")]
		public string Text { get; set; }

		[Params (32, 128, 512, 8192)]
		public int Length { get; set; }

		[Params ("Valid", "Early", "Late")]
		public string Error { get; set; }

		[GlobalSetup]
		public void Setup ()
		{
			string text = Text switch {
				"Ascii" => "ordinary ascii text ",
				"Latin" => "caf\u00e9 d\u00e9j\u00e0 ",
				"Cjk" => "\u65e5\u672c\u8a9e",
				"Emoji" => "\U0001f600\U0001f680",
				"Mixed" => "\u00e9 " + new string ('a', 65) + " \u65e5\U0001f600\r\n ",
				_ => throw new InvalidOperationException ()
			};
			int unitLength = Encoding.UTF8.GetByteCount (text);
			int copies = (Length + unitLength - 1) / unitLength;
			data = Encoding.UTF8.GetBytes (string.Concat (Enumerable.Repeat (text, copies))).Take (Length).ToArray ();
			int truncated = Utf8.IndexOfInvalidSequenceCore (data);
			if (truncated >= 0)
				Array.Fill (data, (byte) 'a', truncated, data.Length - truncated);
			if (Error == "Early")
				data[0] = 0xff;
			else if (Error == "Late")
				data[data.Length - 1] = 0xff;

			if (ValidateThenLocateError () != IndexOfInvalidSequence ())
				throw new InvalidOperationException ($"UTF-8 positions differ: {Text}/{Length}/{Error}.");
		}

		[Benchmark (Baseline = true, OperationsPerInvoke = 64)]
		public int ValidateThenLocateError ()
		{
			int sum = 0;
			for (int i = 0; i < 64; i++)
				sum += System.Text.Unicode.Utf8.IsValid (data) ? -1 : Utf8.IndexOfInvalidSequenceCore (data);
			return sum;
		}

		[Benchmark (OperationsPerInvoke = 64)]
		public int IndexOfInvalidSequence ()
		{
			int sum = 0;
			for (int i = 0; i < 64; i++)
				sum += Utf8.IndexOfInvalidSequence (data);
			return sum;
		}

	}
}
