namespace N3DS.Core.IO;

public sealed class BundleEntryStream(FileStream file, long start, long length) : SubStream(file, start, length)
{
    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);

        if (disposing)
            file.Dispose();
    }

    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();
        await file.DisposeAsync();
    }
}
