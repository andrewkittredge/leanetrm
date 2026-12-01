using System.Text;
using System.Buffers;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using OpenEtrm.MarketData;

namespace OpenEtrm.Api;

internal sealed record RiskReportChunk(int Index, int Bytes, string Sha256);
internal sealed record RiskReportManifest(string Protocol, string Digest, long Bytes, IReadOnlyList<RiskReportChunk> Chunks);
internal sealed record EncodedRiskReport(string? Inline, RiskReportManifest? Artifact);

internal static class RiskReportEncoding
{
    internal const string Protocol = "risk_report_utf8_chunks_v1";
    internal const int ChunkBytes = 1024 * 1024, InlineBytes = 8 * 1024 * 1024, MaximumBytes = 256 * 1024 * 1024;

    internal static EncodedRiskReport Serialize(JsonObject report, Action<RiskReportChunk, ReadOnlyMemory<byte>> write, CancellationToken ct)
    {
        var pending = new List<byte[]>(); var parts = new List<RiskReportChunk>(); var uploaded = false; long total = 0;
        void Upload(byte[] bytes)
        {
            ct.ThrowIfCancellationRequested();
            var part = new RiskReportChunk(parts.Count, bytes.Length, Convert.ToHexStringLower(SHA256.HashData(bytes)));
            write(part, bytes); ct.ThrowIfCancellationRequested(); parts.Add(part);
        }
        using var buffer = new ChunkBuffer(MaximumBytes, ct, bytes =>
        {
            total += bytes.Length;
            if (!uploaded && total <= InlineBytes) { pending.Add(bytes); return; }
            if (!uploaded) { foreach (var previous in pending) Upload(previous); pending.Clear(); uploaded = true; }
            Upload(bytes);
        });
        using (var writer = new Utf8JsonWriter(buffer)) { report.WriteTo(writer, RiskJobs.Json); writer.Flush(); }
        buffer.Complete();
        if (!uploaded)
        {
            var bytes = new byte[checked((int)total)]; var offset = 0;
            foreach (var part in pending) { part.CopyTo(bytes, offset); offset += part.Length; }
            return new(Encoding.UTF8.GetString(bytes), null);
        }
        var canonical = Protocol + "\n" + string.Concat(parts.Select(p => $"{p.Index}:{p.Bytes}:{p.Sha256}\n"));
        return new(null, new(Protocol, Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(canonical))), total, parts));
    }

    // Count serialized bytes without creating another complete string/UTF-8 copy.
    internal static void RequireSize<T>(T value, int maximum, CancellationToken ct)
    {
        using var buffer = new ChunkBuffer(maximum, ct, _ => { });
        using (var writer = new Utf8JsonWriter(buffer)) { JsonSerializer.Serialize(writer, value, RiskJobs.Json); writer.Flush(); }
        buffer.Complete();
    }

    private sealed class ChunkBuffer(int maximum, CancellationToken ct, Action<byte[]> emit) : IBufferWriter<byte>, IDisposable
    {
        private byte[] buffer = ArrayPool<byte>.Shared.Rent(ChunkBytes);
        private int used; private long total;
        public void Advance(int count)
        {
            ct.ThrowIfCancellationRequested();
            if (count < 0 || count > buffer.Length - used) throw new ArgumentOutOfRangeException(nameof(count));
            total += count; if (total > maximum) throw new MarketDataException("risk_result_limit", "The complete retained report exceeds its bounded storage contract.");
            used += count;
            while (used >= ChunkBytes)
            {
                emit(buffer.AsSpan(0, ChunkBytes).ToArray()); used -= ChunkBytes;
                buffer.AsSpan(ChunkBytes, used).CopyTo(buffer);
                ct.ThrowIfCancellationRequested();
            }
        }
        public Memory<byte> GetMemory(int sizeHint = 0) { Ensure(sizeHint); return buffer.AsMemory(used); }
        public Span<byte> GetSpan(int sizeHint = 0) { Ensure(sizeHint); return buffer.AsSpan(used); }
        private void Ensure(int hint)
        {
            ct.ThrowIfCancellationRequested();
            if (hint < 0) throw new ArgumentOutOfRangeException(nameof(hint));
            hint = Math.Max(1, hint);
            if (hint > maximum) throw new MarketDataException("risk_result_limit", "A retained report token exceeds its bounded storage contract.");
            if (buffer.Length - used >= hint) return;
            var next = ArrayPool<byte>.Shared.Rent(checked(used + hint)); buffer.AsSpan(0, used).CopyTo(next);
            ArrayPool<byte>.Shared.Return(buffer); buffer = next;
        }
        internal void Complete() { ct.ThrowIfCancellationRequested(); if (used > 0) { emit(buffer.AsSpan(0, used).ToArray()); used = 0; } ct.ThrowIfCancellationRequested(); }
        public void Dispose() { ArrayPool<byte>.Shared.Return(buffer); buffer = []; }
    }
}
