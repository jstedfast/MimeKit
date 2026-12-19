//
// OpenPgpScanOptions.cs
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

namespace MimeKit.Cryptography {
	/// <summary>
	/// The storage mode for an inline OpenPGP scan.
	/// </summary>
	/// <remarks>
	/// The storage mode determines whether and where the scan retains the transfer-decoded
	/// bytes. It does not affect which blocks are detected.
	/// </remarks>
	public enum OpenPgpScanStorage
	{
		/// <summary>
		/// Keep the entire snapshot in memory.
		/// </summary>
		Memory,

		/// <summary>
		/// Move the snapshot to a private temporary file above the memory threshold.
		/// </summary>
		/// <remarks>
		/// The file is removed when the document and all open views have been disposed.
		/// Deletion is not secure erasure.
		/// </remarks>
		Buffered,

		/// <summary>
		/// Keep only block and segment metadata.
		/// </summary>
		DetectionOnly
	}

	/// <summary>
	/// Storage and resource limits for an inline OpenPGP document.
	/// </summary>
	/// <remarks>
	/// The scan copies the options before reading the document. Subsequent changes do not
	/// affect the scan or operations on the resulting blocks.
	/// </remarks>
	public sealed class OpenPgpScanOptions
	{
		OpenPgpScanStorage storage;
		int memoryThreshold = 1024 * 1024;
		long maxDecodedBytes = 64 * 1024 * 1024;
		long maxOutputBytes = 64 * 1024 * 1024;
		int maxBlocks = 1024;

		/// <summary>
		/// Initialize a new instance of the <see cref="OpenPgpScanOptions"/> class.
		/// </summary>
		/// <remarks>
		/// Creates a set of options that keeps the decoded document in memory and applies
		/// the default resource limits.
		/// </remarks>
		public OpenPgpScanOptions ()
		{
		}

		/// <summary>
		/// Get or set the snapshot storage mode.
		/// </summary>
		/// <remarks>
		/// Use <see cref="OpenPgpScanStorage.DetectionOnly"/> to locate blocks without
		/// retaining their contents. Reading or processing a block requires a snapshot.
		/// </remarks>
		/// <value>The storage mode. The default is <see cref="OpenPgpScanStorage.Memory"/>.</value>
		/// <exception cref="System.ArgumentOutOfRangeException">
		/// <paramref name="value"/> is not a valid storage mode.
		/// </exception>
		public OpenPgpScanStorage Storage {
			get { return storage; }
			set {
				if (value < OpenPgpScanStorage.Memory || value > OpenPgpScanStorage.DetectionOnly)
					throw new ArgumentOutOfRangeException (nameof (value));

				storage = value;
			}
		}

		/// <summary>
		/// Get or set the memory threshold for buffered snapshots.
		/// </summary>
		/// <remarks>
		/// In <see cref="OpenPgpScanStorage.Buffered"/> mode, the snapshot moves to a
		/// temporary file only when the decoded length exceeds this threshold.
		/// </remarks>
		/// <value>The threshold in bytes. The default is 1 MiB.</value>
		/// <exception cref="System.ArgumentOutOfRangeException">
		/// <paramref name="value"/> is less than <c>1</c>.
		/// </exception>
		public int MemoryThreshold {
			get { return memoryThreshold; }
			set {
				if (value < 1)
					throw new ArgumentOutOfRangeException (nameof (value));

				memoryThreshold = value;
			}
		}

		/// <summary>
		/// Get or set the maximum decoded document size.
		/// </summary>
		/// <remarks>
		/// This limit applies to the entire document, including bytes outside OpenPGP
		/// blocks, in every storage mode.
		/// </remarks>
		/// <value>The maximum decoded length in bytes. The default is 64 MiB.</value>
		/// <exception cref="System.ArgumentOutOfRangeException">
		/// <paramref name="value"/> is less than <c>1</c>.
		/// </exception>
		public long MaxDecodedBytes {
			get { return maxDecodedBytes; }
			set {
				if (value < 1)
					throw new ArgumentOutOfRangeException (nameof (value));

				maxDecodedBytes = value;
			}
		}

		/// <summary>
		/// Get or set the maximum number of OpenPGP blocks in a document.
		/// </summary>
		/// <remarks>
		/// Incomplete blocks and standalone signatures count toward this limit.
		/// A clear-signed message and its signature count as one block.
		/// </remarks>
		/// <value>The maximum number of blocks. The default is 1024.</value>
		/// <exception cref="System.ArgumentOutOfRangeException">
		/// <paramref name="value"/> is less than <c>1</c>.
		/// </exception>
		public int MaxBlocks {
			get { return maxBlocks; }
			set {
				if (value < 1)
					throw new ArgumentOutOfRangeException (nameof (value));

				maxBlocks = value;
			}
		}

		/// <summary>
		/// Get or set the maximum size of an extracted payload.
		/// </summary>
		/// <remarks>
		/// This limit applies separately to each verification or decryption operation.
		/// The decompressed packet stream may contain up to 64 KiB more than this limit
		/// to accommodate packet headers and signatures.
		/// </remarks>
		/// <value>The maximum payload size in bytes. The default is 64 MiB.</value>
		/// <exception cref="System.ArgumentOutOfRangeException">
		/// <paramref name="value"/> is less than <c>1</c>.
		/// </exception>
		public long MaxOutputBytes {
			get { return maxOutputBytes; }
			set {
				if (value < 1)
					throw new ArgumentOutOfRangeException (nameof (value));

				maxOutputBytes = value;
			}
		}

		internal OpenPgpScanOptions Copy ()
		{
			return (OpenPgpScanOptions) MemberwiseClone ();
		}

		internal Func<System.IO.Stream>? TemporaryStreamFactory { get; set; }
	}
}
