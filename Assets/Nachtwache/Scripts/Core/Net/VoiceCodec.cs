using System;

namespace Nachtwache.Core.Net
{
    /// <summary>
    /// Voice codec: IMA ADPCM, 4 bits per sample (16 kHz mono → 64 kbit/s). Pure C#, no native
    /// plugin, so it runs everywhere Unity does and is covered by the core tests.
    /// Every frame starts with its own predictor state, so a lost packet only loses that frame.
    /// Layout: [int16 predictor][byte step index][byte reserved][N/2 bytes of nibbles].
    /// </summary>
    public static class VoiceCodec
    {
        public const int HeaderBytes = 4;

        private static readonly int[] IndexTable = { -1, -1, -1, -1, 2, 4, 6, 8, -1, -1, -1, -1, 2, 4, 6, 8 };

        private static readonly int[] StepTable =
        {
            7, 8, 9, 10, 11, 12, 13, 14, 16, 17, 19, 21, 23, 25, 28, 31, 34, 37, 41, 45, 50, 55, 60, 66, 73, 80, 88, 97,
            107, 118, 130, 143, 157, 173, 190, 209, 230, 253, 279, 307, 337, 371, 408, 449, 494, 544, 598, 658, 724,
            796, 876, 963, 1060, 1166, 1282, 1411, 1552, 1707, 1878, 2066, 2272, 2499, 2749, 3024, 3327, 3660, 4026,
            4428, 4871, 5358, 5894, 6484, 7132, 7845, 8630, 9493, 10442, 11487, 12635, 13899, 15289, 16818, 18500,
            20350, 22385, 24623, 27086, 29794, 32767,
        };

        /// <summary>Encoded size of a frame with <paramref name="samples"/> samples (rounded up to even).</summary>
        public static int EncodedSize(int samples) => HeaderBytes + (samples + 1) / 2;

        /// <summary>Samples contained in an encoded frame.</summary>
        public static int DecodedLength(byte[] data) => data == null || data.Length < HeaderBytes ? 0 : (data.Length - HeaderBytes) * 2;

        private static short ToPcm(float s)
        {
            if (s > 1f) s = 1f;
            else if (s < -1f) s = -1f;
            return (short)(s * 32767f);
        }

        /// <summary>Encode <paramref name="count"/> float samples (-1..1) starting at <paramref name="offset"/>.</summary>
        public static byte[] Encode(float[] samples, int offset, int count)
        {
            if (samples == null) throw new ArgumentNullException(nameof(samples));
            if (offset < 0 || count < 0 || offset + count > samples.Length) throw new ArgumentOutOfRangeException(nameof(count));
            var outp = new byte[EncodedSize(count)];
            int predictor = count > 0 ? ToPcm(samples[offset]) : 0;
            int index = count > 1 ? InitialIndex(Math.Abs(ToPcm(samples[offset + 1]) - predictor)) : 0;
            outp[0] = (byte)(predictor & 0xff);
            outp[1] = (byte)((predictor >> 8) & 0xff);
            outp[2] = (byte)index;
            outp[3] = 0;
            for (int i = 0; i < count; i++)
            {
                int sample = ToPcm(samples[offset + i]);
                int step = StepTable[index];
                int diff = sample - predictor;
                int nibble = 0;
                if (diff < 0) { nibble = 8; diff = -diff; }
                int delta = step >> 3;
                if (diff >= step) { nibble |= 4; diff -= step; delta += step; }
                step >>= 1;
                if (diff >= step) { nibble |= 2; diff -= step; delta += step; }
                step >>= 1;
                if (diff >= step) { nibble |= 1; delta += step; }
                predictor += (nibble & 8) != 0 ? -delta : delta;
                predictor = Clamp(predictor, short.MinValue, short.MaxValue);
                index = Clamp(index + IndexTable[nibble], 0, StepTable.Length - 1);
                int b = HeaderBytes + i / 2;
                if ((i & 1) == 0) outp[b] = (byte)nibble;
                else outp[b] |= (byte)(nibble << 4);
            }
            return outp;
        }

        /// <summary>
        /// Decode a frame into <paramref name="output"/> (floats -1..1). Returns the number of
        /// samples written, 0 for malformed data.
        /// </summary>
        public static int Decode(byte[] data, float[] output, int offset = 0)
        {
            int n = DecodedLength(data);
            if (n == 0 || output == null || offset < 0 || offset + n > output.Length) return 0;
            int predictor = (short)(data[0] | (data[1] << 8));
            int index = data[2];
            if (index >= StepTable.Length) return 0;
            for (int i = 0; i < n; i++)
            {
                int b = data[HeaderBytes + i / 2];
                int nibble = (i & 1) == 0 ? b & 0x0f : b >> 4;
                int step = StepTable[index];
                int delta = step >> 3;
                if ((nibble & 4) != 0) delta += step;
                if ((nibble & 2) != 0) delta += step >> 1;
                if ((nibble & 1) != 0) delta += step >> 2;
                predictor += (nibble & 8) != 0 ? -delta : delta;
                predictor = Clamp(predictor, short.MinValue, short.MaxValue);
                index = Clamp(index + IndexTable[nibble], 0, StepTable.Length - 1);
                output[offset + i] = predictor / 32768f;
            }
            return n;
        }

        private static int InitialIndex(int diff)
        {
            int idx = 0;
            while (idx < StepTable.Length - 1 && StepTable[idx] < diff) idx++;
            return idx;
        }

        private static int Clamp(int v, int min, int max) => v < min ? min : v > max ? max : v;
    }
}
