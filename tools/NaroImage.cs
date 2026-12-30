using System;
using System.IO;
using System.Linq;
using System.Reflection;

[assembly:AssemblyVersion("1.2.0.0")]
[assembly:AssemblyFileVersion("1.2.0.0")]
[assembly:AssemblyInformationalVersion("1.2")]

// Isolated, optional Magick.NET worker. Restrict decoding to three raster formats.
internal static class NaroImage
{
    static string Header(Stream input)
    {
        var b=new byte[32];if(input.Read(b,0,32)!=32)throw new InvalidDataException();
        input.Position=0;
        if(b[0]==255 && b[1]==216 && b[2]==255)return "Jpeg";
        if(b.Take(8).SequenceEqual(new byte[]{137,80,78,71,13,10,26,10})){
            if(b[24]>8)throw new InvalidDataException("PNG > 8 bit");
            using(var reader=new BinaryReader(input,System.Text.Encoding.ASCII,true)){
                input.Position=8;
                while(input.Position+8<=input.Length){
                    var length=BitConverter.ToUInt32(reader.ReadBytes(4).Reverse().ToArray(),0);
                    var name=new string(reader.ReadChars(4));
                    if(name=="acTL")throw new InvalidDataException("APNG");
                    if(name=="IDAT")break;
                    input.Seek(length+4L,SeekOrigin.Current);
                }
            }
            input.Position=0;return "Png";
        }
        if(System.Text.Encoding.ASCII.GetString(b,0,4)=="RIFF" && System.Text.Encoding.ASCII.GetString(b,8,4)=="WEBP"){
            if(b[15]==88 && (b[20]&2)!=0)throw new InvalidDataException("Animated WebP");
            return "WebP";
        }
        throw new InvalidDataException("PNG / JPEG / WebP");
    }
    static int Main(string[] args)
    {
        if(args.Length>0 && args[0]=="--test-arguments"){
            Console.OutputEncoding=new System.Text.UTF8Encoding(false);
            Console.Write(string.Join("|",args.Skip(1)));
            return 0;
        }
        if(args.Length!=5)return 1;
        try{
            var folder=args[0];
            var core=Assembly.LoadFrom(Path.Combine(folder,"Magick.NET.Core.dll"));
            var app=Assembly.LoadFrom(Path.Combine(folder,"Magick.NET-Q8-x64.dll"));
            var format=core.GetType("ImageMagick.MagickFormat",true);
            var collection=app.GetType("ImageMagick.MagickImageCollection",true);
            app.GetType("ImageMagick.MagickNET").GetMethod("SetNativeLibraryDirectory").Invoke(null,new object[]{folder});
            var limits=app.GetType("ImageMagick.ResourceLimits");
            foreach(string dimension in new[]{"Width","Height"})limits.GetProperty(dimension).SetValue(null,20000UL,null);
            limits.GetProperty("Memory").SetValue(null,512UL*1024*1024,null);
            limits.GetProperty("Disk").SetValue(null,1024UL*1024*1024,null);
            var target=Enum.Parse(format,args[3],true);
            if(!new[]{"png","jpeg","webp"}.Contains(args[3]))return 2;
            using(var list=(IDisposable)Activator.CreateInstance(collection))
            using(var input=File.OpenRead(args[1])){
                var source=Enum.Parse(format,Header(input),true);
                collection.GetMethod("Read",new[]{typeof(Stream),format}).Invoke(list,new object[]{input,source});
                if((int)collection.GetProperty("Count").GetValue(list,null)!=1)throw new InvalidDataException("Animation");
                var img=collection.GetProperty("Item").GetValue(list,new object[]{0});
                var type=img.GetType();
                if(args[3]=="jpeg" && (bool)type.GetProperty("HasAlpha").GetValue(img,null))throw new InvalidDataException("Alpha → PNG / WebP");
                type.GetMethod("AutoOrient",Type.EmptyTypes).Invoke(img,null);
                type.GetProperty("Quality").SetValue(img,uint.Parse(args[4]),null);
                using(var output=File.Open(args[2],FileMode.CreateNew,FileAccess.Write))
                    type.GetMethod("Write",new[]{typeof(Stream),format}).Invoke(img,new object[]{output,target});
            }
            return 0;
        }catch(Exception e){Console.Error.WriteLine(e.GetBaseException().Message);return 1;}
    }
}
