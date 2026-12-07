//
// TextUtilsTests.cs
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

using MimeKit.Text;

namespace UnitTests.Text {
	[TestFixture]
	public class TextUtilsTests
	{
		[Test]
		public void TestFindSuccessiveUrlsInSlice ()
		{
			const string prefix = "ignore@example.net | ";
			const string body = "\U0001f4e7 (www.example.org), then me@example.org.";
			var text = (prefix + body + " ignore@example.net").AsSpan (prefix.Length, body.Length);

			Assert.That (TextUtils.TryFindUrl (text, out int index, out int length, out var href), Is.True);
			Assert.That (index, Is.EqualTo (4));
			Assert.That (text.Slice (index, length).ToString (), Is.EqualTo ("www.example.org"));
			Assert.That (href, Is.EqualTo ("http://www.example.org"));

			text = text.Slice (index + length);
			Assert.That (TextUtils.TryFindUrl (text, out index, out length, out href), Is.True);
			Assert.That (text.Slice (index, length).ToString (), Is.EqualTo ("me@example.org"));
			Assert.That (href, Is.EqualTo ("mailto:me@example.org"));

			Assert.That (TextUtils.TryFindUrl (text.Slice (index + length), out index, out length, out href), Is.False);
			Assert.That (index, Is.Zero);
			Assert.That (length, Is.Zero);
			Assert.That (href, Is.Null);
		}

		[Test]
		public void TestFindExplicitUrl ()
		{
			const string url = "HTTPS://example.org/Foo_(bar)?a=1&b=2";
			Assert.That (TextUtils.TryFindUrl ("(" + url + ").", out int index, out int length, out var href), Is.True);
			Assert.That (index, Is.EqualTo (1));
			Assert.That (length, Is.EqualTo (url.Length));
			Assert.That (href, Is.EqualTo (url));
		}
	}
}
