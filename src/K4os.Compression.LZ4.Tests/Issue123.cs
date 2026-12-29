using System;
using TestHelpers;
using Xunit;

namespace K4os.Compression.LZ4.Tests
{
	// https://github.com/MiloszKrajewski/K4os.Compression.LZ4/issues/123
	// When the exact compressed length is not known, the buffer passed to PartialDecode is
	// longer than the encoded block. Trailing bytes must not turn a decodable block into an
	// error: as long as the target can be filled from the encoded data, decoding should
	// succeed and stop at the end of the block.
	public class Issue123
	{
		public static readonly TheoryData<int, int, int> PaddedInputs = new() {
			// inputLength, padding, targetLength
			{ 13, 1, 13 },
			{ 13, 7, 13 },
			{ 100, 1, 100 },
			{ 100, 4, 100 },
			{ 1000, 1, 1000 },
			{ 1000, 7, 1000 },
			{ 16384, 1, 16384 },
			{ 65536, 3, 65536 },
			{ 16384, 1, 8192 },
			{ 16384, 1, 10 },
		};

		[Theory]
		[MemberData(nameof(PaddedInputs))]
		public void DecodesWhenInputIsLongerThanEncodedBlock(
			int inputLength, int padding, int targetLength)
		{
			var source = Lorem.Create(inputLength);
			var encoded = new byte[LZ4Codec.MaximumOutputSize(inputLength)];
			var encodedLength = LZ4Codec.Encode(source.AsSpan(), encoded.AsSpan());
			Assert.InRange(encodedLength, 1, encoded.Length);

			var padded = new byte[encodedLength + padding];
			encoded.AsSpan(0, encodedLength).CopyTo(padded);
			padded.AsSpan(encodedLength).Fill(0xFF); // trailing bytes, not part of the block

			var decoded = new byte[targetLength];
			var decodedLength = LZ4Codec.PartialDecode(padded.AsSpan(), decoded.AsSpan());

			Assert.Equal(targetLength, decodedLength);
			Assert.Equal(source.AsSpan(0, targetLength).ToArray(), decoded);
		}

		// An input that ends inside a literal length must be rejected: the length is
		// incomplete, and the remaining bytes are not literals. Without this check the
		// clamp below would copy them and report a successful decode.
		[Theory]
		[InlineData(24, 1000)]
		[InlineData(5, 1000)]
		[InlineData(24, 15)]
		[InlineData(64, 4096)]
		public void RejectsInputEndingInsideLiteralLength(int inputLength, int targetLength)
		{
			var source = new byte[inputLength];
			source.AsSpan().Fill(0xFF);
			var decoded = new byte[targetLength];

			Assert.True(LZ4Codec.PartialDecode(source.AsSpan(), decoded.AsSpan()) < 0);
		}
	}
}
