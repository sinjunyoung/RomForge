using Patch.Core.Formats.Xdelta.Models;
using System.Runtime.CompilerServices;
using System.Runtime.ExceptionServices;

namespace Patch.Core.Formats.Xdelta.Services;

public sealed class Xd3Decoder
{
    private const int NearSize = 4;
    private const int SameSize = 3 * 256;
    private const ulong SameStart = 2 + NearSize;

    private readonly Stream _patch;
    private readonly IXd3Source? _source;
    private readonly bool _hasSecondary;
    private readonly SecondaryDecoders? _secondary;
    private readonly Xd3Dinst[] _codeTable = Xd3CodeTable.Rfc3284;
    private readonly ulong[] _near = new ulong[NearSize];
    private readonly ulong[] _same = new ulong[SameSize];
    private readonly byte[][] _buffers = [[], []];
    private byte[] _win = [];
    private int _current;
    private bool _finished;

    public Xd3Decoder(Stream patch, IXd3Source? source)
    {
        _patch = patch;
        _source = source;
        _hasSecondary = ReadHeader(patch, out byte secondaryId);
        _secondary = _hasSecondary ? new SecondaryDecoders(secondaryId) : null;
    }

    public static byte[] Decode(byte[] patch, IXd3Source? source)
    {
        using var input = new MemoryStream(patch, writable: false);
        using var output = new MemoryStream();

        Decode(input, source, output);

        return output.ToArray();
    }

    public static void Decode(Stream patch, IXd3Source? source, Stream output, Action<long>? onProgress = null, CancellationToken ct = default)
    {
        var decoder = new Xd3Decoder(patch, source);
        Task? pending = null;
        long written = 0;

        try
        {
            while (true)
            {
                ct.ThrowIfCancellationRequested();

                bool more = decoder.DecodeNext(out byte[] buffer, out int length);

                if (pending != null)
                {
                    var task = pending;

                    pending = null;
                    task.GetAwaiter().GetResult();
                }

                if (!more)
                    break;

                pending = Task.Run(() =>
                {
                    output.Write(buffer, 0, length);
                    written += length;
                    onProgress?.Invoke(written);
                });
            }

            output.Flush();
        }
        catch
        {
            try
            {
                pending?.Wait();
            }
            catch
            {
            }

            throw;
        }
    }

    public static long MeasureTargetLength(Stream patch)
    {
        long start = patch.Position;

        try
        {
            ReadHeader(patch, out _);

            long total = 0;
            int winInd;

            while ((winInd = patch.ReadByte()) >= 0)
            {
                if ((winInd & Xd3Constants.VcdSrcOrTgt) != 0)
                {
                    ReadSize(patch);
                    ReadOffset(patch);
                }

                ulong encLen = ReadSize(patch);
                long encStart = patch.Position;

                total += (long)ReadSize(patch);
                patch.Position = encStart + (long)encLen;
            }

            return total;
        }
        finally
        {
            patch.Position = start;
        }
    }

    public bool DecodeNext(out byte[] buffer, out int length)
    {
        buffer = [];
        length = 0;

        if (_finished)
            return false;

        int winInd = _patch.ReadByte();

        if (winInd < 0)
        {
            _finished = true;
            return false;
        }

        if ((winInd & Xd3Constants.VcdInvWin) != 0)
            throw new Xd3Exception("unrecognized window indicator bits set");

        ulong cpyLen = 0;
        long cpyOff = 0;

        if ((winInd & Xd3Constants.VcdSrcOrTgt) != 0)
        {
            if ((winInd & Xd3Constants.VcdTarget) != 0)
                throw new Xd3Exception("VCD_TARGET not implemented");

            cpyLen = ReadSize(_patch);
            ulong off = ReadOffset(_patch);

            if (off > long.MaxValue)
                throw new Xd3Exception("source offset too large");

            cpyOff = (long)off;

            if (_source is null)
                throw new Xd3Exception("source input required");

            if (cpyLen > long.MaxValue || (ulong)cpyOff + cpyLen > (ulong)_source.Length)
                throw new Xd3Exception("source file too short");
        }

        ulong encLen = ReadSize(_patch);

        if (encLen > int.MaxValue)
            throw new Xd3Exception("window encoding too large");

        if (_win.Length < (int)encLen)
            _win = new byte[encLen];

        byte[] win = _win;

        ReadExactly(_patch, win, (int)encLen);

        int pos = 0;
        int end = (int)encLen;
        ulong tgtLen = Xd3VarInt.ReadSize64(win, ref pos, end);

        if (pos == end)
            throw new Xd3Exception("further input required");

        byte delInd = win[pos++];

        if ((delInd & Xd3Constants.VcdInvDel) != 0)
            throw new Xd3Exception("unrecognized delta indicator bits set");

        if (delInd != 0 && !_hasSecondary)
            throw new Xd3Exception("invalid delta indicator bits set");

        ulong dataLen = Xd3VarInt.ReadSize64(win, ref pos, end);
        ulong instLen = Xd3VarInt.ReadSize64(win, ref pos, end);
        ulong addrLen = Xd3VarInt.ReadSize64(win, ref pos, end);
        bool hasCksum = (winInd & Xd3Constants.VcdAdler32) != 0;
        uint declaredAdler = 0;

        if (hasCksum)
        {
            if (end - pos < 4)
                throw new Xd3Exception("further input required");

            declaredAdler = (uint)(win[pos] << 24 | win[pos + 1] << 16 | win[pos + 2] << 8 | win[pos + 3]);
            pos += 4;
        }

        if (dataLen > encLen || instLen > encLen || addrLen > encLen)
            throw new Xd3Exception("incorrect encoding length (redundant)");

        ulong encLenCheck = 1UL + Xd3VarInt.SizeofUint64(tgtLen) + Xd3VarInt.SizeofUint64(dataLen) + Xd3VarInt.SizeofUint64(instLen) + Xd3VarInt.SizeofUint64(addrLen) + dataLen + instLen + addrLen + (hasCksum ? 4UL : 0UL);

        if (encLen != encLenCheck)
            throw new Xd3Exception("incorrect encoding length (redundant)");

        if (tgtLen > int.MaxValue)
            throw new Xd3Exception("target window too large");

        int dataStart = pos;
        int instStart = dataStart + (int)dataLen;
        int addrStart = instStart + (int)instLen;

        ArraySegment<byte> data, inst, addr;

        if (delInd == 0)
        {
            data = new ArraySegment<byte>(win, dataStart, (int)dataLen);
            inst = new ArraySegment<byte>(win, instStart, (int)instLen);
            addr = new ArraySegment<byte>(win, addrStart, (int)addrLen);
        }
        else
        {
            _secondary!.DecodeSections(win, delInd, dataStart, (int)dataLen, instStart, (int)instLen, addrStart, (int)addrLen, out data, out inst, out addr);
        }

        if (_buffers[_current].Length < (int)tgtLen)
            _buffers[_current] = new byte[tgtLen];

        byte[] target = _buffers[_current];

        Array.Clear(_near);
        Array.Clear(_same);

        var state = new ExecState(data, inst, addr, target.AsSpan(0, (int)tgtLen), _source, cpyOff, cpyLen, _codeTable, _near, _same);

        state.Run();

        if (hasCksum && Adler32.Compute(1, target.AsSpan(0, (int)tgtLen)) != declaredAdler)
            throw new Xd3Exception("target window checksum mismatch: the supplied source likely does not match the one used to create this patch");

        _current ^= 1;
        buffer = target;
        length = (int)tgtLen;

        return true;
    }

    private static bool ReadHeader(Stream patch, out byte secondaryId)
    {
        Span<byte> magic = stackalloc byte[5];

        if (patch.ReadAtLeast(magic, 5, throwOnEndOfStream: false) < 5 || magic[0] != Xd3Constants.VcdMagic1 || magic[1] != Xd3Constants.VcdMagic2 || magic[2] != Xd3Constants.VcdMagic3)
            throw new Xd3Exception("not a VCDIFF input");

        if (magic[3] != 0)
            throw new Xd3Exception("VCDIFF input version > 0 is not supported");

        byte hdrInd = magic[4];

        if ((hdrInd & Xd3Constants.VcdInvHdr) != 0)
            throw new Xd3Exception("unrecognized header indicator bits set");

        bool hasSecondary = (hdrInd & Xd3Constants.VcdSecondary) != 0;

        secondaryId = hasSecondary ? ReadByte(patch) : (byte)0;

        if ((hdrInd & Xd3Constants.VcdCodeTable) != 0)
            throw new Xd3Exception("custom code table not supported");

        if ((hdrInd & Xd3Constants.VcdAppHeader) != 0)
        {
            ulong appLen = ReadSize(patch);

            if (appLen > int.MaxValue)
                throw new Xd3Exception("application header too large");

            if (patch.CanSeek)
                patch.Seek((long)appLen, SeekOrigin.Current);
            else
                ReadExactly(patch, new byte[appLen], (int)appLen);
        }

        return hasSecondary;
    }

    private static byte ReadByte(Stream s)
    {
        int b = s.ReadByte();

        if (b < 0)
            throw new Xd3Exception("further input required");

        return (byte)b;
    }

    private static void ReadExactly(Stream s, byte[] buffer, int count)
    {
        if (s.ReadAtLeast(buffer.AsSpan(0, count), count, throwOnEndOfStream: false) < count)
            throw new Xd3Exception("further input required");
    }

    private static ulong ReadSize(Stream s)
    {
        ulong val = 0;

        while (true)
        {
            if ((val & Xd3VarInt.Uint64OflowMask) != 0)
                throw new Xd3Exception("overflow in read_integer");

            byte next = ReadByte(s);

            val = (val << 7) | ((ulong)next & 0x7f);

            if ((next & 0x80) == 0)
                return val;
        }
    }

    private static ulong ReadOffset(Stream s)
    {
        ulong val = 0;

        while (true)
        {
            if ((val & Xd3VarInt.Uint64OflowMask) != 0)
                throw new Xd3Exception("overflow in read_integer");

            byte next = ReadByte(s);

            val = (val << 7) | ((ulong)next & 0x7f);

            if ((next & 0x80) == 0)
                return val;
        }
    }

    private ref struct ExecState
    {
        private readonly ReadOnlySpan<byte> _data;
        private readonly ReadOnlySpan<byte> _inst;
        private readonly ReadOnlySpan<byte> _addr;
        private readonly Span<byte> _target;
        private readonly ReadOnlySpan<byte> _srcWin;
        private readonly IXd3Source? _source;
        private readonly long _cpyOff;
        private readonly ulong _cpyLen;
        private readonly ulong _maxPos;
        private readonly bool _srcMapped;
        private readonly Xd3Dinst[] _table;
        private readonly ulong[] _near;
        private readonly ulong[] _same;
        private int _dp;
        private int _ip;
        private int _ap;
        private int _op;
        private ulong _here;
        private int _nextSlot;

        public ExecState(ArraySegment<byte> data, ArraySegment<byte> inst, ArraySegment<byte> addr, Span<byte> target, IXd3Source? source, long cpyOff, ulong cpyLen, Xd3Dinst[] table, ulong[] near, ulong[] same)
        {
            _data = data;
            _inst = inst;
            _addr = addr;
            _target = target;
            _source = source;
            _cpyOff = cpyOff;
            _cpyLen = cpyLen;
            _maxPos = cpyLen + (ulong)target.Length;
            _table = table;
            _near = near;
            _same = same;
            _here = cpyLen;

            if (cpyLen > 0 && cpyLen <= int.MaxValue)
            {
                _srcWin = source!.GetSpan(cpyOff, (int)cpyLen);
                _srcMapped = true;
            }
        }

        public void Run()
        {
            while (_ip < _inst.Length)
            {
                Xd3Dinst d = _table[_inst[_ip++]];

                if (d.Type1 != Xd3Constants.Xd3Noop)
                    Half(d.Type1, d.Size1);

                if (d.Type2 != Xd3Constants.Xd3Noop)
                    Half(d.Type2, d.Size2);
            }

            if (_op != _target.Length)
                throw new Xd3Exception("wrong window length");

            if (_dp != _data.Length)
                throw new Xd3Exception("extra data section");

            if (_ap != _addr.Length)
                throw new Xd3Exception("extra address section");
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static ulong ReadVar(ReadOnlySpan<byte> buf, ref int pos)
        {
            ulong val = 0;

            while (true)
            {
                if ((uint)pos >= (uint)buf.Length)
                    throw new Xd3Exception("end-of-input in read_integer");

                if ((val & Xd3VarInt.Uint64OflowMask) != 0)
                    throw new Xd3Exception("overflow in read_integer");

                byte next = buf[pos++];

                val = (val << 7) | ((ulong)next & 0x7f);

                if ((next & 0x80) == 0)
                    return val;
            }
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private void Half(byte type, byte sizeField)
        {
            ulong size = sizeField != 0 ? sizeField : ReadVar(_inst, ref _ip);
            ulong here = _here;

            if (size > _maxPos - here)
                throw new Xd3Exception("size too large");

            int op = _op;
            int len = (int)size;

            if (type == Xd3Constants.Xd3Add)
            {
                if (len > _data.Length - _dp)
                    throw new Xd3Exception("data underflow");

                _data.Slice(_dp, len).CopyTo(_target.Slice(op, len));
                _dp += len;
            }
            else if (type == Xd3Constants.Xd3Run)
            {
                if (_dp >= _data.Length)
                    throw new Xd3Exception("data underflow");

                _target.Slice(op, len).Fill(_data[_dp++]);
            }
            else
            {
                ulong mode = (ulong)(type - Xd3Constants.Xd3Cpy);
                ulong a;

                if (mode < SameStart)
                {
                    a = ReadVar(_addr, ref _ap);

                    if (mode == Xd3Constants.VcdHere)
                        a = here - a;
                    else if (mode != Xd3Constants.VcdSelf)
                        a += _near[mode - 2];
                }
                else
                {
                    if ((uint)_ap >= (uint)_addr.Length)
                        throw new Xd3Exception("address underflow");

                    a = _same[(int)(mode - SameStart) * 256 + _addr[_ap++]];
                }

                _near[_nextSlot] = a;
                _nextSlot = (_nextSlot + 1) & (NearSize - 1);
                _same[(int)(a % SameSize)] = a;

                if (a >= here)
                    throw new Xd3Exception("address too large");

                if (a < _cpyLen)
                {
                    if (size > _cpyLen - a)
                        throw new Xd3Exception("size too large");

                    ReadOnlySpan<byte> from = _srcMapped ? _srcWin.Slice((int)a, len) : _source!.GetSpan(_cpyOff + (long)a, len);

                    from.CopyTo(_target.Slice(op, len));
                }
                else
                {
                    int src = (int)(a - _cpyLen);
                    int gap = op - src;

                    if (gap >= len)
                    {
                        _target.Slice(src, len).CopyTo(_target.Slice(op, len));
                    }
                    else if (gap == 1)
                    {
                        _target.Slice(op, len).Fill(_target[src]);
                    }
                    else
                    {
                        int written = 0;

                        while (written < len)
                        {
                            int chunk = Math.Min(gap + written, len - written);

                            _target.Slice(src, chunk).CopyTo(_target.Slice(op + written, chunk));
                            written += chunk;
                        }
                    }
                }
            }

            _here = here + size;
            _op = op + len;
        }
    }

    private sealed class SecondaryDecoders(byte secondaryId)
    {
        private readonly Xd3FgkDecoder?[] _fgk = new Xd3FgkDecoder?[3];
        private readonly Xd3LzmaDecoder?[] _lzma = new Xd3LzmaDecoder?[3];

        public void DecodeSections(byte[] win, byte delInd, int dataStart, int dataLen, int instStart, int instLen, int addrStart, int addrLen, out ArraySegment<byte> data, out ArraySegment<byte> inst, out ArraySegment<byte> addr)
        {
            bool dataComp = (delInd & Xd3Constants.VcdDataComp) != 0;
            bool instComp = (delInd & Xd3Constants.VcdInstComp) != 0;
            bool addrComp = (delInd & Xd3Constants.VcdAddrComp) != 0;
            ArraySegment<byte> d = default, i = default, a = default;

            try
            {
                Parallel.Invoke(
                    () => d = dataComp ? Decode(win, dataStart, dataLen, 0) : new ArraySegment<byte>(win, dataStart, dataLen),
                    () => i = instComp ? Decode(win, instStart, instLen, 1) : new ArraySegment<byte>(win, instStart, instLen),
                    () => a = addrComp ? Decode(win, addrStart, addrLen, 2) : new ArraySegment<byte>(win, addrStart, addrLen));
            }
            catch (AggregateException ex) when (ex.InnerExceptions.Count > 0)
            {
                ExceptionDispatchInfo.Capture(ex.InnerExceptions[0]).Throw();
                throw;
            }

            data = d;
            inst = i;
            addr = a;
        }

        private ArraySegment<byte> Decode(byte[] win, int start, int length, int slot)
        {
            int pos = start;
            int end = start + length;
            ulong decSize = Xd3VarInt.ReadSize64(win, ref pos, end);

            if (decSize == 0)
                throw new Xd3Exception("secondary decoder invalid output size");

            if (decSize > int.MaxValue)
                throw new Xd3Exception("secondary decoder output too large");

            ArraySegment<byte> result;

            switch (secondaryId)
            {
                case (byte)Xd3SecondaryId.Djw:
                    result = Xd3DjwDecoder.DecodeHuff(win, ref pos, end, (int)decSize);
                    break;
                case (byte)Xd3SecondaryId.Fgk:
                    result = (_fgk[slot] ??= new Xd3FgkDecoder()).Decode(win, ref pos, end, (int)decSize);
                    break;
                case (byte)Xd3SecondaryId.Lzma:
                    result = (_lzma[slot] ??= new Xd3LzmaDecoder()).Decode(win, ref pos, end, (int)decSize);
                    break;
                default:
                    throw new Xd3Exception("unknown secondary compressor ID");
            }

            if (pos != end)
                throw new Xd3Exception("secondary decoder finished with unused input");

            return result;
        }
    }
}
