using System.Diagnostics;

// One scheduler for all installer downloads. A second download shares the budget
// and cannot consume an additional full link's worth of bandwidth.
internal sealed class DownloadBudget(int kibPerSecond)
{
    private readonly object gate = new();
    private readonly int bytesPerSecond = checked(kibPerSecond * 1024);
    private long next;

    internal Stream Apply(FileStream file) => bytesPerSecond == 0 ? file : new PacedFile(file, this);

    private Task Reserve(int bytes, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        long wait;
        lock (gate)
        {
            var now = Stopwatch.GetTimestamp();
            var start = Math.Max(now, next);
            next = start + (bytes * Stopwatch.Frequency + bytesPerSecond - 1) / bytesPerSecond;
            wait = start - now;
        }
        return wait == 0 ? Task.CompletedTask : Task.Delay(TimeSpan.FromSeconds((double)wait / Stopwatch.Frequency), token);
    }

    // Preserve Length, Position and Seek so ASP.NET can still serve byte ranges,
    // validator requests and HEAD without reserving time for a complete installer.
    private sealed class PacedFile(FileStream source, DownloadBudget budget) : Stream
    {
        public override bool CanRead => true;
        public override bool CanSeek => source.CanSeek;
        public override bool CanWrite => false;
        public override long Length => source.Length;
        public override long Position { get => source.Position; set => source.Position = value; }
        public override long Seek(long offset, SeekOrigin origin) => source.Seek(offset, origin);
        public override void Flush() { }
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException("Async reads only.");
        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken token) =>
            ReadAsync(buffer.AsMemory(offset, count), token).AsTask();

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken token = default)
        {
            int size = Math.Min(16 * 1024, Math.Min(buffer.Length, Math.Max(1024, budget.bytesPerSecond / 50)));
            int n = await source.ReadAsync(buffer[..size], token);
            if (n > 0) await budget.Reserve(n, token);
            return n;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) source.Dispose();
            base.Dispose(disposing);
        }
    }
}
