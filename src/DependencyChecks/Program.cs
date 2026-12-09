using System.IO.Pipelines;
using System.Reflection;
using System.Runtime.Versioning;
using System.Text;
using K4os.Compression.LZ4;
using K4os.Compression.LZ4.Streams;

namespace DependencyChecks;

public static class Program
{
	private const string LoremIpsum =
		"Lorem ipsum dolor sit amet, consectetur adipiscing elit, sed do eiusmod tempor " +
		"incididunt ut labore et dolore magna aliqua. Ut enim ad minim veniam, quis nostrud " +
		"exercitation ullamco laboris nisi ut aliquip ex ea commodo consequat. Duis aute " +
		"irure dolor in reprehenderit in voluptate velit esse cillum dolore eu fugiat nulla " +
		"pariatur. Excepteur sint occaecat cupidatat non proident, sunt in culpa qui officia " +
		"deserunt mollit anim id est laborum.\n";

	public static int Main()
	{
		var original = BuildPayload();
		var failures = 0;

		failures += Run("block", () => BlockRoundtrip(original));
		failures += Run("stream", () => StreamRoundtrip(original));
		failures += Run("pipe", () => PipeRoundtrip(original).GetAwaiter().GetResult());

		Console.WriteLine(
			$"{(failures == 0 ? "OK  " : "FAIL")} " +
			$"{typeof(Program).Assembly.GetCustomAttribute<TargetFrameworkAttribute>()?.FrameworkName} " +
			$"(lz4 asset: {typeof(LZ4Codec).Assembly.GetCustomAttribute<TargetFrameworkAttribute>()?.FrameworkName})");
		return failures == 0 ? 0 : 1;
	}

	private static byte[] BuildPayload()
	{
		// ~512KB, so there are multiple blocks in the frame
		var text = new StringBuilder();
		for (var i = 0; text.Length < 512 * 1024; i++)
			text.Append(i).Append(' ').Append(LoremIpsum);
		return Encoding.UTF8.GetBytes(text.ToString());
	}

	private static int Run(string name, Action action)
	{
		try
		{
			action();
			return 0;
		}
		catch (Exception e)
		{
			Console.WriteLine($"FAIL {name}: {e.GetType().Name}: {e.Message}");
			return 1;
		}
	}

	private static void AssertEqual(string name, byte[] expected, byte[] actual)
	{
		if (!expected.AsSpan().SequenceEqual(actual))
			throw new InvalidOperationException($"{name}: round-trip mismatch");
	}

	private static void BlockRoundtrip(byte[] original)
	{
		var encoded = new byte[LZ4Codec.MaximumOutputSize(original.Length)];
		var encodedLength = LZ4Codec.Encode(original, 0, original.Length, encoded, 0, encoded.Length);
		var decoded = new byte[original.Length];
		var decodedLength = LZ4Codec.Decode(encoded, 0, encodedLength, decoded, 0, decoded.Length);
		if (decodedLength != original.Length)
			throw new InvalidOperationException("block: wrong decoded length");
		AssertEqual("block", original, decoded);
	}

	private static void StreamRoundtrip(byte[] original)
	{
		var compressed = new MemoryStream();
		using (var encoder = LZ4Stream.Encode(compressed, LZ4Level.L03_HC, leaveOpen: true))
			encoder.Write(original, 0, original.Length);

		compressed.Position = 0;
		var decoded = new MemoryStream();
		using (var decoder = LZ4Stream.Decode(compressed, leaveOpen: true))
			decoder.CopyTo(decoded);

		AssertEqual("stream", original, decoded.ToArray());
	}

	private static async Task PipeRoundtrip(byte[] original)
	{
		// no back-pressure: encoder and decoder run one after another on the same thread
		var pipe = new Pipe(new PipeOptions(pauseWriterThreshold: 0));

		var encoder = LZ4Frame.Encode(pipe.Writer, new LZ4EncoderSettings { CompressionLevel = LZ4Level.L00_FAST },
			leaveOpen: false); // explicit, otherwise overload for IBufferWriter<byte> wins (silently writes nothing to pipe);
		try
		{
			await encoder.WriteManyBytesAsync(CancellationToken.None, original);
			await encoder.CloseFrameAsync(CancellationToken.None);
		}
		finally
		{
			encoder.Dispose();
		}

		var decoded = new MemoryStream();
		var decoder = LZ4Frame.Decode(pipe.Reader);
		try
		{
			var buffer = new byte[16 * 1024];
			int read;
			while ((read = await decoder.ReadManyBytesAsync(CancellationToken.None, buffer)) > 0)
				decoded.Write(buffer, 0, read);
		}
		finally
		{
			decoder.Dispose();
		}

		AssertEqual("pipe", original, decoded.ToArray());
	}
}
