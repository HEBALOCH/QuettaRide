using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Formats;
using SixLabors.ImageSharp.Formats.Jpeg;
using SixLabors.ImageSharp.Processing;
using Microsoft.EntityFrameworkCore;

namespace QuettaRide;

internal static class PrivateImages
{
    public static async Task Store(Stream input,string path,bool portrait,CancellationToken ct)
    {
        try
        {
            using var buffer=new MemoryStream();
            await input.CopyToAsync(buffer,ct);
            buffer.Position=0;
            var info=await Image.IdentifyAsync(buffer,ct);
            if(info.Metadata.DecodedImageFormat?.Name is not ("JPEG" or "PNG") ||
               info.Width<1 || info.Height<1 || (long)info.Width*info.Height>20_000_000)
                throw new RuleError("Choose a JPEG or PNG under 20 megapixels.",400);
            buffer.Position=0;
            using var image=await Image.LoadAsync(new DecoderOptions{MaxFrames=1},buffer,ct);
            image.Mutate(x=>x.AutoOrient());
            int max=portrait?320:2000;
            if(image.Width>max||image.Height>max)
                image.Mutate(x=>x.Resize(new ResizeOptions{Size=new Size(max,max),Mode=ResizeMode.Max}));
            await image.SaveAsJpegAsync(path,new JpegEncoder{Quality=85,SkipMetadata=true},ct);
        }
        catch(UnknownImageFormatException){throw new RuleError("Unsupported image.",400);}
        catch(InvalidImageContentException){throw new RuleError("Damaged image.",400);}
    }

    public static async Task Retire(RideDb db,DateTime cutoff,CancellationToken ct)
    {
        // Preserve the current submission for each type while staff need it for approval.
        await db.Set<Document>().Where(d=>d.Created<cutoff&&
            (d.Status=="Rejected"||db.Set<Document>().Any(n=>n.RiderId==d.RiderId&&n.Kind==d.Kind&&n.Created>d.Created)))
            .ExecuteDeleteAsync(ct);
    }

    public static async Task CollectOrphans(RideDb db,string root,DateTime cutoff,CancellationToken ct)
    {
        string dir=Path.Combine(root,"documents");
        if(!Directory.Exists(dir))return;
        foreach(var path in Directory.EnumerateFiles(dir)){
            string key=Path.GetFileName(path);
            if(Guid.TryParseExact(key,"N",out _)&&File.GetLastWriteTimeUtc(path)<cutoff&&
               !await db.Set<Document>().AnyAsync(d=>d.FileKey==key,ct))File.Delete(path);
        }
    }
}
