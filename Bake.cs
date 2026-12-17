using PicoGK;
using System.Diagnostics;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace GenerativeModeling;

static class Bake
{
    // One file per layer. Packed signed normals reduce GPU memory.
    [StructLayout(LayoutKind.Sequential)]
    struct Vertex
    {
        public Vector3 Position;
        public uint Normal;
    }

    static uint Pack(Vector3 v)
    {
        static uint Byte(float n) => (uint)(int)(n*127) & 255;
        v = Vector3.Normalize(v);
        return Byte(v.X) | (Byte(v.Y)<<8) | (Byte(v.Z)<<16);
    }

    static void Write(Mesh mesh, string file, bool split)
    {
        var verts = new Vertex[mesh.nVertexCount()];
        var normals = new Vector3[verts.Length];
        for (int i=0; i<verts.Length; i++) verts[i].Position = mesh.vecVertexAt(i);
        int faces = mesh.nTriangleCount();
        var index = new int[3*faces];
        for(int i=0; i<faces; i++)
        {
            var t = mesh.oTriangleAt(i);
            var a = verts[t.A].Position;
            var normal = Vector3.Cross(verts[t.B].Position-a,verts[t.C].Position-a);
            normals[t.A]+=normal;
            normals[t.B]+=normal;
            normals[t.C]+=normal;
            index[3*i]=t.A;
            index[3*i+1]=t.B;
            index[3*i+2]=t.C;
        }
        for(int i=0; i<verts.Length; i++) verts[i].Normal=Pack(normals[i]);

        static void Save(string path, Span<Vertex> points, Span<int> indices)
        {
            using var stream=File.Create(path);
            using var writer=new BinaryWriter(stream);
            writer.Write(points.Length);
            writer.Write(indices.Length/3);
            stream.Write(MemoryMarshal.AsBytes(points));
            stream.Write(MemoryMarshal.AsBytes(indices));
        }
        if(!split) { Save(file,verts,index); return; }

        // Remap each chunk to local indices. Normals were computed across
        // the complete surface so adjacent chunks have no lighting seam.
        const int stride=3*4_000_000;
        var map=new int[verts.Length];
        var points=new Vertex[Math.Min(verts.Length,stride)];
        Array.Fill(map,-1);
        for (int start=0;start<index.Length;start+=stride)
        {
            int n=Math.Min(stride,index.Length-start), used=0;
            var local=new int[n];
            for(int i=0;i<n;i++)
            {
                int k=index[start+i];
                if(map[k]<0)
                {
                    points[used]=verts[k];
                    map[k]=used++;
                }
                local[i]=map[k];
            }
            Save($"{file}-{start/stride}.bin",points.AsSpan(0,used),local);
            for(int i=0;i<n;i++) map[index[start+i]]=-1;
        }
    }


    public static int ExchangerGrid(string[] args)
    {
        if(args.Length is <2 or >3 || (args.Length==3 && args[2]!="vdb")
            || args[1] is not ("0.4" or "0.2"))
        {
            Console.Error.WriteLine("Usage: exchanger (0.4|0.2) [vdb]");
            return 1;
        }
        float pitch=float.Parse(args[1]);
        using var lib=new Library(pitch);
        var hx=new Exchanger(lib);
        string dir=Path.Combine("wwwroot/geometry/gyroid",args[1]);
        string volumes=Path.Combine("out/gyroid",args[1]);
        Directory.CreateDirectory(dir);
        Directory.CreateDirectory(volumes);
        var timer=Stopwatch.StartNew();
        var info=new List<object>();
        void Save(string id,Voxels field)
        {
            string file=Path.Combine(dir,id+".bin");
            if(args.Length==3) field.SaveToVdbFile(Path.Combine(volumes,id+".vdb"));
            using var mesh=field.mshAsMesh();
            int faces=mesh.nTriangleCount();
            if(faces==0) throw new InvalidDataException("Empty layer: "+id);
            Write(mesh,file,false);
            long bytes=new FileInfo(file).Length;
            info.Add(new {id,faces,bytes,chunks=1});
            Console.WriteLine($"{timer.Elapsed.TotalSeconds:F1}s  {id}  {faces:N0} triangles  {bytes/1048576.0:F1} MiB");
        }

        using(var body=hx.Body()) Save("body",body);
        using(var rotor=hx.Rotor()) Save("rotor",rotor);
        using(var trim=hx.Hardware()) Save("hardware",trim);
        using(var bridges=hx.Bridges()) Save("bridges",bridges);
        using var warm=hx.Circuit(true);
        using var cool=hx.Circuit(false);
        using(var overlap=warm.voxBoolIntersect(cool))
            if(!overlap.bIsEmpty()) throw new InvalidDataException("The coolant volumes intersect.");
        using var core=hx.Monolith(warm,cool);
        core.CalculateProperties(out float metalMm3,out _);
        Console.WriteLine($"Enclosed aluminium core: {metalMm3/1000:F2} cm³");
        if(args.Length==3)
        {
            core.SaveToVdbFile(Path.Combine(volumes,"monolith.vdb"));
            using var whole=core.mshAsMesh();
            whole.SaveToStlFile(Path.Combine(volumes,"monolith.stl"));
        }
        using(var covers=hx.Covers(core)) Save("covers",covers);
        Save("core",core);
        // Keep the display fills just inside the cavities to avoid coincident faces.
        const int revealPercent=40;
        foreach(var (id,fill) in new[]{("warm",warm),("cool",cool)})
        {
            fill.Trim(new BBox3(new(-129,-60,0),new(120,60,90)));
            fill.Offset(-.12f);
            Save(id,fill);
            // Cap the partial coolant mesh for the static cutaway GLB.
            fill.Trim(new BBox3(new(-132,-60,0),new(120,60,32+52*revealPercent/100f)));
            using var clipped=fill.mshAsMesh();
            Write(clipped,Path.Combine(volumes,id+"-cut.bin"),false);
        }
        var manifest=new {pitch,period=Exchanger.Period,sheet=Exchanger.Sheet,metalMm3,layers=info};
        File.WriteAllText(Path.Combine(dir,"manifest.json"),JsonSerializer.Serialize(manifest));
        return 0;
    }
    public static int Run(string[] args)
    {
        if(args.Length<2 || !float.TryParse(args[1],out float pitch) || !(pitch >= .015f && pitch <= .5f))
        {
            Console.Error.WriteLine("Usage: cutaway <voxel spacing in mm> [vdb] [layer]");
            return 1;
        }
        bool master=args.Contains("vdb"), fine=args.Contains("fine");
        string dir=Path.Combine(master ? "out" : "wwwroot/geometry", $"{pitch:0.###}");
        Directory.CreateDirectory(dir);
        if(fine) Directory.CreateDirectory($"out/{pitch:0.###}");
        using var lib = new Library(pitch);
        var model = new Cutaway(lib);
        (string id, Func<Voxels> make)[] layers = [
            ("spindle",model.Spindle), ("vanes",model.Vanes), ("casing",model.Casing),
            ("liners",model.Liners), ("tubes",model.Tubes), ("weave",model.Weave)];
        var info = new List<object>();
        using var proc = Process.GetCurrentProcess();
        foreach(var (id, make) in layers)
        {
            if(args.Skip(2).Any(x=>x!="vdb" && x!="fine") && !args.Contains(id)) continue;
            var time=Stopwatch.StartNew();
            Console.WriteLine($"Building {id} at {pitch} mm");
            using var field=make();
            Console.WriteLine($"  {time.Elapsed.TotalSeconds:F2}s  field {field.nMemUsage()/1048576.0:F1} MiB");
            var file=Path.Combine(dir,id+(master?".vdb":fine?"":".bin"));
            int faces=0;
            if(master) field.SaveToVdbFile(file);
            else
            {
                if(fine) field.SaveToVdbFile($"out/{pitch:0.###}/{id}.vdb");
                using var mesh=field.mshAsMesh();
                faces = mesh.nTriangleCount();
                Write(mesh,file,fine);
            }
            proc.Refresh();
            long bytes=fine ? Directory.GetFiles(dir,id+"-*.bin").Sum(f=>new FileInfo(f).Length) : new FileInfo(file).Length;
            var layer=new {id,faces,bytes,chunks=fine?(faces+3_999_999)/4_000_000:1};
            info.Add(layer);
            if(fine) File.WriteAllText(file+".json", JsonSerializer.Serialize(layer));
            Console.WriteLine($"  {time.Elapsed.TotalSeconds:F2}s  {faces:N0} triangles  {bytes/1048576.0:F1} MiB saved  peak {proc.PeakWorkingSet64/1048576.0:F1} MiB");
        }
        if(info.Count==layers.Length)
            File.WriteAllText(Path.Combine(dir,"manifest.json"),JsonSerializer.Serialize(new {pitch, layers=info}));
        return info.Count==0 ? 1 : 0;
    }
}
