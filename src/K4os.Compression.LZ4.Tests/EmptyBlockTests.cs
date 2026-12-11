using System;
using Xunit;

namespace K4os.Compression.LZ4.Tests
{
	// An empty input is encoded by liblz4 as a block made of a single zero token (0x00),
	// and that block decodes to 0 bytes.
	public class EmptyBlockTests
	{
		public static TheoryData<LZ4Level, bool> Levels()
		{
			var data = new TheoryData<LZ4Level, bool>();
			foreach (var enforce32 in new[] { false, true })
			foreach (LZ4Level level in Enum.GetValues(typeof(LZ4Level)))
				data.Add(level, enforce32);
			return data;
		}

		private static T WithEngine<T>(bool enforce32, Func<T> action)
		{
			try
			{
				LZ4Codec.Enforce32 = enforce32;
				return action();
			}
			finally
			{
				LZ4Codec.Enforce32 = false;
			}
		}

		[Theory]
		[MemberData(nameof(Levels))]
		public void EmptySpanEncodesToSingleZeroToken(LZ4Level level, bool enforce32)
		{
			var target = new byte[LZ4Codec.MaximumOutputSize(0)];
			target.AsSpan().Fill(0xA5);
			var encoded = WithEngine(
				enforce32, () => LZ4Codec.Encode(ReadOnlySpan<byte>.Empty, target.AsSpan(), level));
			Assert.Equal(1, encoded);
			Assert.Equal(0, target[0]);
		}

		[Theory]
		[MemberData(nameof(Levels))]
		public void EmptyArrayEncodesToSingleZeroToken(LZ4Level level, bool enforce32)
		{
			var target = new byte[16];
			var encoded = WithEngine(
				enforce32,
				() => LZ4Codec.Encode(Array.Empty<byte>(), 0, 0, target, 0, target.Length, level));
			Assert.Equal(1, encoded);
			Assert.Equal(0, target[0]);
		}

		[Theory]
		[MemberData(nameof(Levels))]
		public void EmptyInputDoesNotFitInEmptyTarget(LZ4Level level, bool enforce32)
		{
			var encoded = WithEngine(
				enforce32, () => LZ4Codec.Encode(ReadOnlySpan<byte>.Empty, Span<byte>.Empty, level));
			Assert.True(encoded < 0);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void SingleZeroTokenDecodesToNothing(bool enforce32) =>
			WithEngine(enforce32, () => { DecodeSingleZeroToken(); return 0; });

		private static void DecodeSingleZeroToken()
		{
			var block = new byte[] { 0 };
			Assert.Equal(0, LZ4Codec.Decode(block.AsSpan(), Span<byte>.Empty));
			Assert.Equal(0, LZ4Codec.Decode(block.AsSpan(), new byte[16].AsSpan()));
			Assert.Equal(0, LZ4Codec.Decode(block, 0, 1, Array.Empty<byte>(), 0, 0));
			Assert.Equal(0, LZ4Codec.PartialDecode(block.AsSpan(), new byte[16].AsSpan()));
			Assert.Equal(
				0, LZ4Codec.Decode(block.AsSpan(), new byte[16].AsSpan(), new byte[64].AsSpan()));
		}

		[Theory]
		[MemberData(nameof(Levels))]
		public void EmptyInputRoundtrips(LZ4Level level, bool enforce32)
		{
			var encoded = new byte[16];
			var decoded = WithEngine(
				enforce32, () => {
					var encodedLength = LZ4Codec.Encode(
						ReadOnlySpan<byte>.Empty, encoded.AsSpan(), level);
					return LZ4Codec.Decode(encoded.AsSpan(0, encodedLength), Span<byte>.Empty);
				});
			Assert.Equal(0, decoded);
		}

		[Fact]
		public void PicklingEmptyInputStillRoundtrips()
		{
			var pickled = LZ4Pickler.Pickle(Array.Empty<byte>());
			Assert.Empty(LZ4Pickler.Unpickle(pickled));
		}
	}
}
