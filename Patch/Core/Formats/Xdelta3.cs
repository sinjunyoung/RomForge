using Common.Localization;
using Common.Models;
using Common.Services;
using Patch.Core.Formats.Xdelta.Models;
using Patch.Core.Formats.Xdelta.Services;

namespace Patch.Core.Formats;

public static class Xdelta3
{
    private const int StreamChunkSize = 4 * 1024 * 1024;

    public static Stream OpenDecoder(Func<Stream> openSource, long sourceLength, Func<Stream> openPatch, long patchLength, IProgress<ProgressInfo>? progress = null, CancellationToken ct = default)
    {
        var source = OpenSource(openSource, sourceLength, progress, ct);

        try
        {
            return new DecodeStream(source, (IDisposable)source, openPatch, patchLength, sourceLength, progress, ct);
        }
        catch
        {
            ((IDisposable)source).Dispose();
            throw;
        }
    }

    public static void ApplyPatch(string sourcePath, string patchPath, string outputPath, IProgress<ProgressInfo>? progress = null, CancellationToken ct = default)
    {
        ValidateInputFiles(sourcePath, patchPath);

        long sourceSize = new FileInfo(sourcePath).Length;
        long patchSize = new FileInfo(patchPath).Length;

        using var decoder = OpenDecoder(() => OpenSequential(sourcePath), sourceSize, () => OpenSequential(patchPath), patchSize, progress, ct);
        using var outStream = new FileStream(outputPath, FileMode.Create, FileAccess.Write, FileShare.None, StreamChunkSize);

        decoder.CopyTo(outStream, StreamChunkSize);
    }

    public static byte[] ApplyPatch(byte[] sourceData, byte[] patchData, IProgress<ProgressInfo>? progress = null, CancellationToken ct = default)
    {
        if (patchData.Length == 0)
            throw new InvalidOperationException(Loc.S.ErrPatchDataEmpty);

        using var decoder = new DecodeStream(new Xd3MemorySource(sourceData), null, () => new MemoryStream(patchData, false), patchData.Length, sourceData.Length, progress, ct);
        using var outStream = new MemoryStream(sourceData.Length);

        decoder.CopyTo(outStream, StreamChunkSize);

        return outStream.ToArray();
    }

    private static FileStream OpenSequential(string path) => new(path, FileMode.Open, FileAccess.Read, FileShare.Read, StreamChunkSize, FileOptions.SequentialScan);

    private static IXd3Source OpenSource(Func<Stream> openSource, long sourceLength, IProgress<ProgressInfo>? progress, CancellationToken ct)
    {
        var stream = openSource();

        try
        {
            if (stream is FileStream file && file.CanSeek && file.Position == 0 && file.Length == sourceLength)
                return new Xd3MappedFileSource(file);

            using (stream)
                return LoadSource(stream, sourceLength, progress, ct);
        }
        catch
        {
            stream.Dispose();
            throw;
        }
    }

    private static Xd3NativeBufferSource LoadSource(Stream stream, long size, IProgress<ProgressInfo>? progress, CancellationToken ct)
    {
        var buffer = new Xd3NativeBufferSource(size);

        try
        {
            Action<long, long>? report = progress is null || size <= 0 ? null : new ProgressReporter(Loc.S.StatusLoadingSource, string.Empty, size, progress).CreateAction();
            long offset = 0;

            while (offset < size)
            {
                ct.ThrowIfCancellationRequested();

                int chunk = (int)Math.Min(StreamChunkSize, size - offset);
                int n = stream.Read(buffer.GetWritableSpan(offset, chunk));

                if (n <= 0)
                    throw new InvalidOperationException(Loc.S.ErrSourceFileReadError);

                offset += n;

                report?.Invoke(offset, size);
            }

            return buffer;
        }
        catch
        {
            buffer.Dispose();
            throw;
        }
    }

    private static InvalidOperationException Translate(Xd3Exception ex)
    {
        if (ex.Message.Contains("checksum mismatch", StringComparison.OrdinalIgnoreCase))
            return new InvalidOperationException(Loc.S.ErrPatchApplyError(Loc.S.ErrXd3InvalidInput), ex);

        if (ex.Message.Contains("not supported", StringComparison.OrdinalIgnoreCase) || ex.Message.Contains("not implemented", StringComparison.OrdinalIgnoreCase))
            return new InvalidOperationException(Loc.S.ErrPatchApplyError(Loc.S.ErrXd3Unimplemented), ex);

        return new InvalidOperationException(Loc.S.ErrPatchApplyError(ex.Message), ex);
    }

    private static void ValidateInputFiles(params string[] paths)
    {
        foreach (var path in paths)
            if (!File.Exists(path))
                throw new FileNotFoundException(Loc.S.ErrFileNotFoundName(path));
    }

    private sealed class DecodeStream : Stream
    {
        private readonly IDisposable? _ownedSource;
        private readonly Stream _patch;
        private readonly Xd3Decoder _decoder;
        private readonly Action<long, long>? _report;
        private readonly long _total;
        private readonly bool _exactTotal;
        private readonly CancellationToken _ct;

        private Task<(byte[] Buffer, int Length)?>? _next;
        private byte[] _current = [];
        private int _pos;
        private int _count;
        private long _written;
        private bool _finished;
        private bool _disposed;

        public DecodeStream(IXd3Source source, IDisposable? ownedSource, Func<Stream> openPatch, long patchLength, long sourceLength, IProgress<ProgressInfo>? progress, CancellationToken ct)
        {
            if (patchLength <= 0)
                throw new InvalidOperationException(Loc.S.ErrPatchFileEmpty);

            _ownedSource = ownedSource;
            _ct = ct;
            _patch = openPatch();

            try
            {
                if (_patch.CanSeek)
                {
                    _total = Math.Max(Xd3Decoder.MeasureTargetLength(_patch), 1);
                    _exactTotal = true;
                }
                else
                {
                    _total = Math.Max(sourceLength, 1);
                }

                _decoder = new Xd3Decoder(_patch, source);
            }
            catch (Xd3Exception ex)
            {
                _patch.Dispose();
                throw Translate(ex);
            }
            catch
            {
                _patch.Dispose();
                throw;
            }

            _report = progress is null ? null : new ProgressReporter(Loc.S.StatusApplyingPatch, string.Empty, _total, progress).CreateAction();
            _next = StartNext();
        }

        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override void Flush()
        {
        }

        public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));

        public override int Read(Span<byte> buffer)
        {
            int total = 0;

            while (total < buffer.Length)
            {
                if (_pos >= _count && !Fill())
                    break;

                int copy = Math.Min(buffer.Length - total, _count - _pos);

                _current.AsSpan(_pos, copy).CopyTo(buffer[total..]);

                _pos += copy;
                total += copy;
            }

            return total;
        }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        protected override void Dispose(bool disposing)
        {
            if (!_disposed)
            {
                _disposed = true;

                try
                {
                    _next?.Wait();
                }
                catch
                {
                }

                _next = null;
                _patch.Dispose();
                _ownedSource?.Dispose();
            }

            base.Dispose(disposing);
        }

        private Task<(byte[] Buffer, int Length)?> StartNext() => Task.Run<(byte[] Buffer, int Length)?>(() =>
        {
            _ct.ThrowIfCancellationRequested();

            return _decoder.DecodeNext(out byte[] buffer, out int length) ? (buffer, length) : null;
        });

        private bool Fill()
        {
            if (_finished)
                return false;

            _ct.ThrowIfCancellationRequested();

            var task = _next!;

            _next = null;

            (byte[] Buffer, int Length)? window;

            try
            {
                window = task.GetAwaiter().GetResult();
            }
            catch (Xd3Exception ex)
            {
                _finished = true;
                throw Translate(ex);
            }
            catch
            {
                _finished = true;
                throw;
            }

            if (window is null)
            {
                _finished = true;
                _report?.Invoke(_total, _total);

                return false;
            }

            _current = window.Value.Buffer;
            _count = window.Value.Length;
            _pos = 0;
            _written += _count;

            _report?.Invoke(_exactTotal ? Math.Min(_written, _total) : Math.Min(_written, _total - 1), _total);

            _next = StartNext();

            return true;
        }
    }
}
