using System.IO;
using System.Runtime.InteropServices;
using Wamp.Models;
using Windows.Storage;

namespace Wamp.Services;

public static partial class AudioMetadataReader
{
    public static readonly HashSet<string> SupportedExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".flac", ".mp3", ".wav", ".m4a", ".aac", ".wma", ".ogg", ".opus", ".aiff", ".aif"
    };

    private static readonly int[] Mpeg1Layer3Bitrates =
        [0, 32, 40, 48, 56, 64, 80, 96, 112, 128, 160, 192, 224, 256, 320, 0];
    private static readonly int[] Mpeg2Layer3Bitrates =
        [0, 8, 16, 24, 32, 40, 48, 56, 64, 80, 96, 112, 128, 144, 160, 0];
    private static readonly int[] Mpeg1SampleRates = [44100, 48000, 32000, 0];
    private static readonly int[] Mpeg2SampleRates = [22050, 24000, 16000, 0];
    private static readonly int[] Mpeg25SampleRates = [11025, 12000, 8000, 0];

    [LibraryImport("shlwapi.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int StrCmpLogicalW(string psz1, string psz2);

    public static bool IsSupportedFile(string path)
        => SupportedExtensions.Contains(Path.GetExtension(path));

    public static TrackItem ReadBasicMetadata(string filePath, int index = 1)
    {
        string fileName = Path.GetFileName(filePath);
        string ext = Path.GetExtension(filePath).ToLowerInvariant();
        string format = ext.TrimStart('.').ToUpperInvariant();
        if (format == "AIF") format = "AIFF";

        int sampleRate = 0;
        int bitDepth = 0;
        int channels = 0;
        int bitrateKbps = 0;
        TimeSpan duration = TimeSpan.Zero;

        try
        {
            var info = new FileInfo(filePath);
            if (info.Exists && info.Length > 0)
            {
                using var fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 4096);
                switch (ext)
                {
                    case ".flac":
                        ParseFlac(fs, info.Length, out sampleRate, out bitDepth, out channels, out duration, out bitrateKbps);
                        break;
                    case ".wav":
                        ParseWav(fs, out sampleRate, out bitDepth, out channels, out duration, out bitrateKbps);
                        break;
                    case ".mp3":
                        ParseMp3(fs, info.Length, out sampleRate, out channels, out duration, out bitrateKbps);
                        break;
                }
            }
        }
        catch
        {
            // Keep partial/default metadata when header cannot be parsed.
        }

        return new TrackItem
        {
            Index = index,
            FilePath = filePath,
            FileName = fileName,
            DisplayTitle = Path.GetFileNameWithoutExtension(filePath),
            Format = format,
            SampleRateHz = sampleRate,
            BitDepth = bitDepth,
            Channels = channels,
            BitrateKbps = bitrateKbps,
            Duration = duration
        };
    }

    public static async Task EnrichFallbackMetadataAsync(TrackItem track)
    {
        if (track.Duration > TimeSpan.Zero && track.BitrateKbps > 0) return;

        try
        {
            var file = await StorageFile.GetFileFromPathAsync(track.FilePath);
            var props = await file.Properties.GetMusicPropertiesAsync();
            if (track.Duration == TimeSpan.Zero && props.Duration > TimeSpan.Zero)
            {
                track.Duration = props.Duration;
            }
            if (track.BitrateKbps == 0 && props.Bitrate > 0)
            {
                track.BitrateKbps = (int)Math.Round(props.Bitrate / 1000.0);
            }
        }
        catch
        {
            // Ignore metadata fallback failures (e.g., unsupported shell property handler).
        }
    }

    public static Task<List<TrackItem>> ScanFolderAsync(
        string folderPath,
        bool includeSubfolders,
        CancellationToken cancellationToken = default)
    {
        return Task.Run(() =>
        {
            var results = new List<TrackItem>();
            if (string.IsNullOrWhiteSpace(folderPath) || !Directory.Exists(folderPath))
                return results;

            var options = new EnumerationOptions
            {
                RecurseSubdirectories = includeSubfolders,
                IgnoreInaccessible = true,
                MatchCasing = MatchCasing.CaseInsensitive
            };

            var files = new List<string>();
            foreach (var file in Directory.EnumerateFiles(folderPath, "*.*", options))
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (IsSupportedFile(file))
                {
                    files.Add(file);
                }
            }

            files.Sort(StrCmpLogicalW);

            for (int i = 0; i < files.Count; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                results.Add(ReadBasicMetadata(files[i], i + 1));
            }

            return results;
        }, cancellationToken);
    }

    private static void ParseFlac(
        FileStream fs,
        long fileLength,
        out int sampleRate,
        out int bitDepth,
        out int channels,
        out TimeSpan duration,
        out int bitrateKbps)
    {
        sampleRate = 0;
        bitDepth = 0;
        channels = 0;
        duration = TimeSpan.Zero;
        bitrateKbps = 0;

        Span<byte> header = stackalloc byte[42];
        int read = fs.Read(header);
        if (read < 42) return;

        // Magic: "fLaC"
        if (header[0] != 'f' || header[1] != 'L' || header[2] != 'a' || header[3] != 'C')
            return;

        // First metadata block must be STREAMINFO (type 0).
        int blockType = header[4] & 0x7F;
        if (blockType != 0) return;

        // STREAMINFO payload starts at byte 8; bytes 18..25 contain sample rate, channels, bps, total samples.
        sampleRate = (header[18] << 12) | (header[19] << 4) | (header[20] >> 4);
        channels = ((header[20] >> 1) & 0x07) + 1;
        bitDepth = (((header[20] & 0x01) << 4) | (header[21] >> 4)) + 1;

        long totalSamples = ((long)(header[21] & 0x0F) << 32)
            | ((long)header[22] << 24)
            | ((long)header[23] << 16)
            | ((long)header[24] << 8)
            | header[25];

        if (sampleRate > 0 && totalSamples > 0)
        {
            double seconds = (double)totalSamples / sampleRate;
            duration = TimeSpan.FromSeconds(seconds);
            if (seconds > 0)
            {
                bitrateKbps = (int)Math.Round(fileLength * 8.0 / seconds / 1000.0);
            }
        }
    }

    private static void ParseWav(
        FileStream fs,
        out int sampleRate,
        out int bitDepth,
        out int channels,
        out TimeSpan duration,
        out int bitrateKbps)
    {
        sampleRate = 0;
        bitDepth = 0;
        channels = 0;
        duration = TimeSpan.Zero;
        bitrateKbps = 0;

        Span<byte> riff = stackalloc byte[12];
        if (fs.Read(riff) < 12) return;
        if (riff[0] != 'R' || riff[1] != 'I' || riff[2] != 'F' || riff[3] != 'F') return;
        if (riff[8] != 'W' || riff[9] != 'A' || riff[10] != 'V' || riff[11] != 'E') return;

        int byteRate = 0;
        long dataSize = 0;
        Span<byte> chunkHeader = stackalloc byte[8];
        Span<byte> fmtBuf = stackalloc byte[16];

        while (fs.Position + 8 <= fs.Length)
        {
            if (fs.Read(chunkHeader) < 8) break;
            uint chunkSize = BitConverter.ToUInt32(chunkHeader[4..8]);
            long nextChunkPos = fs.Position + chunkSize + (chunkSize & 1);

            if (chunkHeader[0] == 'f' && chunkHeader[1] == 'm' && chunkHeader[2] == 't' && chunkHeader[3] == ' ')
            {
                if (chunkSize >= 16 && fs.Read(fmtBuf) == 16)
                {
                    channels = BitConverter.ToUInt16(fmtBuf[2..4]);
                    sampleRate = BitConverter.ToInt32(fmtBuf[4..8]);
                    byteRate = BitConverter.ToInt32(fmtBuf[8..12]);
                    bitDepth = BitConverter.ToUInt16(fmtBuf[14..16]);
                }
            }
            else if (chunkHeader[0] == 'd' && chunkHeader[1] == 'a' && chunkHeader[2] == 't' && chunkHeader[3] == 'a')
            {
                dataSize = chunkSize;
                if (byteRate > 0) break;
            }

            if (nextChunkPos < fs.Position || nextChunkPos > fs.Length) break;
            if (nextChunkPos > fs.Position) fs.Position = nextChunkPos;
        }

        if (byteRate > 0)
        {
            bitrateKbps = (int)Math.Round(byteRate * 8.0 / 1000.0);
            if (dataSize > 0)
            {
                duration = TimeSpan.FromSeconds((double)dataSize / byteRate);
            }
        }
    }

    private static void ParseMp3(
        FileStream fs,
        long fileLength,
        out int sampleRate,
        out int channels,
        out TimeSpan duration,
        out int bitrateKbps)
    {
        sampleRate = 0;
        channels = 0;
        duration = TimeSpan.Zero;
        bitrateKbps = 0;

        long audioStart = 0;
        Span<byte> id3 = stackalloc byte[10];
        if (fs.Read(id3) == 10 && id3[0] == 'I' && id3[1] == 'D' && id3[2] == '3')
        {
            int size = ((id3[6] & 0x7F) << 21)
                | ((id3[7] & 0x7F) << 14)
                | ((id3[8] & 0x7F) << 7)
                | (id3[9] & 0x7F);
            audioStart = 10 + size;
            if ((id3[5] & 0x10) != 0) audioStart += 10; // ID3v2 footer
        }

        if (audioStart >= fileLength) return;
        fs.Position = audioStart;

        int searchLimit = (int)Math.Min(65536, fileLength - audioStart);
        byte[] buf = new byte[searchLimit];
        int bytesRead = fs.Read(buf, 0, searchLimit);

        for (int i = 0; i <= bytesRead - 4; i++)
        {
            if (buf[i] != 0xFF || (buf[i + 1] & 0xE0) != 0xE0) continue;

            int versionBits = (buf[i + 1] >> 3) & 0x03;
            int layerBits = (buf[i + 1] >> 1) & 0x03;
            int bitrateIdx = (buf[i + 2] >> 4) & 0x0F;
            int sampleRateIdx = (buf[i + 2] >> 2) & 0x03;
            int channelMode = (buf[i + 3] >> 6) & 0x03;

            if (versionBits == 1 || layerBits != 1 || bitrateIdx is 0 or 15 || sampleRateIdx == 3)
                continue;

            int sr = versionBits switch
            {
                3 => Mpeg1SampleRates[sampleRateIdx],
                2 => Mpeg2SampleRates[sampleRateIdx],
                0 => Mpeg25SampleRates[sampleRateIdx],
                _ => 0
            };
            int br = versionBits == 3
                ? Mpeg1Layer3Bitrates[bitrateIdx]
                : Mpeg2Layer3Bitrates[bitrateIdx];

            if (sr <= 0 || br <= 0) continue;

            sampleRate = sr;
            bitrateKbps = br;
            channels = channelMode == 3 ? 1 : 2;

            // Check for Xing / Info VBR header for accurate duration.
            int sideInfoSize = versionBits == 3
                ? (channels == 1 ? 17 : 32)
                : (channels == 1 ? 9 : 17);
            int xingPos = i + 4 + sideInfoSize;
            long audioBytes = fileLength - (audioStart + i);

            if (xingPos + 12 <= bytesRead &&
                ((buf[xingPos] == 'X' && buf[xingPos + 1] == 'i' && buf[xingPos + 2] == 'n' && buf[xingPos + 3] == 'g') ||
                 (buf[xingPos] == 'I' && buf[xingPos + 1] == 'n' && buf[xingPos + 2] == 'f' && buf[xingPos + 3] == 'o')))
            {
                int flags = (buf[xingPos + 4] << 24) | (buf[xingPos + 5] << 16)
                    | (buf[xingPos + 6] << 8) | buf[xingPos + 7];
                if ((flags & 0x01) != 0)
                {
                    uint frameCount = ((uint)buf[xingPos + 8] << 24) | ((uint)buf[xingPos + 9] << 16)
                        | ((uint)buf[xingPos + 10] << 8) | buf[xingPos + 11];
                    int samplesPerFrame = versionBits == 3 ? 1152 : 576;
                    double seconds = (double)frameCount * samplesPerFrame / sr;
                    if (seconds > 0)
                    {
                        duration = TimeSpan.FromSeconds(seconds);
                        bitrateKbps = (int)Math.Round(audioBytes * 8.0 / seconds / 1000.0);
                        return;
                    }
                }
            }

            // Fallback CBR estimate.
            if (audioBytes > 0 && br > 0)
            {
                duration = TimeSpan.FromSeconds(audioBytes * 8.0 / (br * 1000.0));
            }
            return;
        }
    }
}
