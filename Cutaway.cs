using PicoGK;
using System.Numerics;
using static System.MathF;

namespace GenerativeModeling;

// A sculptural reconstruction of the front-right object in the reference.
// Coordinates are in mm. X is across the cut, +Y recedes, Z is vertical.
public sealed class Cutaway(Library lib)
{
    readonly int sides = lib.fVoxelSize < .1f ? 768 : 360;
    static Vector3 Polar(float r, float angle, float z) => new(r*Cos(angle), r*Sin(angle), z+.017f);
    static void Quad(Mesh m, int a, int b, int c, int d)
    {
        m.nAddTriangle(a,b,c);
        m.nAddTriangle(a,c,d);
    }

    // Revolve a closed meridian around the vertical axis. All sections stay
    // clear of the pole, so each strip shares the same index layout.
    void Turn(Mesh m, params (float r, float z)[] profile)
    {
        float area = 0;
        int n = profile.Length;
        for (int k = 0; k < n; k++)
        {
            var a = profile[k];
            var b = profile[(k+1)%n];
            area += a.r*b.z - b.r*a.z;
        }
        if (area < 0) Array.Reverse(profile);
        int start = m.nVertexCount();
        for (int i = 0; i < sides; i++)
            foreach (var p in profile)
                m.nAddVertex(Polar(p.r, Tau*i/sides, p.z));
        for (int i = 0; i < sides; i++)
        {
            int a = start + i*n, b = start + ((i+1)%sides)*n;
            for (int j = 0; j < n; j++)
            {
                int k = (j+1)%n;
                Quad(m, a+j, b+j, b+k, a+k);
            }
        }
    }

    // A ribbon is lofted through rings with independently varying radial
    // limits and phase. Multiple intermediate vertices curve the blade face.
    static void Ribbons(Mesh m, int count, float z0, float z1, float thickness,
        Func<float,(float inner, float outer, float phase)> section, float bow = 0, float shift = 0)
    {
        const int steps = 48, across = 6;
        for (int i = 0; i < count; i++)
        {
            int ix = m.nVertexCount();
            int V(int j, int u, int side) => ix + 2 * (j*(across+1)+u) + side;
            for (int j = 0; j <= steps; j++)
            {
                float t = (float)j/steps;
                var (a,b,turn) = section(t);
                for (int k = 0; k <= across; k++)
                {
                    float u = (float)k/across;
                    float r = a + (b-a)*u;
                    float phi = Tau*(i+shift)/count + turn + bow * u * (1-u);
                    for (int side = 0; side < 2; side++)
                        m.nAddVertex(Polar(r, phi + (side-.5f)*thickness/r, z0+(z1-z0)*t));
                }
            }
            for (int j = 0; j < steps; j++)
            {
                int e = j+1;
                for (int k = 0; k < across; k++)
                {
                    int l = k+1;
                    Quad(m,V(j,k,0),V(j,l,0),V(e,l,0),V(e,k,0));
                    Quad(m,V(j,k,1),V(e,k,1),V(e,l,1),V(j,l,1));
                }
                Quad(m,V(j,0,0),V(e,0,0),V(e,0,1),V(j,0,1));
                Quad(m,V(j,across,0),V(j,across,1),V(e,across,1),V(e,across,0));
            }
            for (int k = 0; k < across; k++)
            {
                int l = k+1;
                Quad(m,V(0,k,0),V(0,k,1),V(0,l,1),V(0,l,0));
                Quad(m,V(steps,k,0),V(steps,l,0),V(steps,l,1),V(steps,k,1));
            }
        }
    }

    static void Join(Voxels v, Mesh m)
    {
        using var shape = new Voxels(m);
        v.BoolAdd(shape);
    }
    static void Slice(Voxels v) =>
        v.Trim(new BBox3(new Vector3(-65,0,-2),new Vector3(65,65,166)));

    public Voxels Spindle()
    {
        using var m = new Mesh(lib);
        Turn(m,(10.6f,0),(11,1),(11,2),(10,2.4f),(10,3.8f),(10.7f,4.2f),
            (10.7f,5),(9.7f,9),(9.1f,14),(9.1f,20),(9.8f,25),(11.3f,31),
            (14.2f,37),(18,42),(22,46),(25,48),(26,48.5f),(26,50),(25.2f,50.4f),
            (25.2f,51),(26,51.3f),(26,53),(25,54.7f),(22,57.5f),(17,63),
            (15.5f,65.5f),(15,68),(15,68.7f),(14.6f,69),(14.6f,70),(15,70.3f),
            (15,101),(15.8f,103),(22,108),(24.5f,111),(26,114),(26,115.5f),
            (25,116),(16,116),(14,118),(13,122),(13,138),(13.6f,139),
            (13.6f,140),(13,140.5f),(13,149),(13.6f,154),(15,158),
            (17,161.5f),(19.8f,164),(17.7f,164),(15,162),(12.7f,158),
            (11,153),(10,147),(10,107),(8,99),(8,45),(6.7f,25),(6.7f,2),(7.7f,0));
        return new Voxels(m);
    }

    public Voxels Vanes()
    {
        using var blades = new Mesh(lib);
        Ribbons(blades,18,8,49,1.10f,t => (
            8.3f + 13*Pow(t,2.15f),
            10.4f + 14.4f*(.5f-.5f*Cos(PI*t)) + .7f*t,
            .06f-.63f*(t*t*(3-2*t))), .25f, .3f);
        Ribbons(blades,22,115.1f,138.5f,.94f,t => (
            12.35f, 14.85f+10.55f*Pow(1-t,2.2f), .22f*t*t), -.1f);
        using var collar = new Mesh(lib);
        Turn(collar,(12.6f,137.6f),(14.9f,137.6f),(14.9f,139),(12.6f,139));
        var v = new Voxels(blades);
        Join(v,collar);
        return v;
    }

    public Voxels Casing()
    {
        using var m = new Mesh(lib);
        Turn(m,(12,0),(53,0),(56,1),(58,3.6f),(59.6f,9),(60,14),(60,105),
            (59.6f,113),(58,118),(56.7f,120),(54,121.5f),(51,122),(50,120),
            (51.5f,116),(53.6f,111),(54,100),(54,59),(53,50),(51,47),
            (52,44),(54.6f,41),(55.5f,37),(55.5f,23),(54.5f,17),(52,12),
            (48,9),(43,7.6f),(29,7.6f),(25,9.5f),(24,17),(22,17),
            (22,8),(20,6),(15,6),(12,4));
        var v = new Voxels(m);
        using var grooves = new Mesh(lib);
        // Recesses in the cut rim and a run of diamond-shaped voids in the foot.
        Turn(grooves,(55,49),(57.4f,51),(58.9f,59),(58.9f,103),(58.4f,112),
             (57,116),(55.5f,114),(55.25f,63),(54,55));
        foreach (float r in new float[] { 29,37,45 })
            Turn(grooves,(r-3.5f,7.8f),(r,2.4f),(r+3.5f,7.8f),(r,11));
        using var voids = new Voxels(grooves);
        v.BoolSubtract(voids);

        using var windows = new Lattice(lib);
        for(int i=0;i<16;i++)
        {
            float a = Tau*(i+.48f)/16;
            windows.AddBeam(Polar(49,a,26),Polar(65,a,26),7.4f,8.4f,true);
        }
        using var holes = new Voxels(windows);
        v.BoolSubtract(holes);
        using var ridge = new Mesh(lib);
        Ribbons(ridge,24,93,121,1.85f,t=>(58.2f-4.8f*Pow(t,4),60.4f+1.5f*Sin(t*PI)-5.9f*Pow(t,5), .26f*t*t),.04f);
        Join(v,ridge);
        Slice(v);
        return v;
    }

    public Voxels Liners()
    {
        using var m = new Mesh(lib);
        // Thin internal shells leave the channels readable at the section plane.
        Turn(m,(28,51),(29,52),(29,116),(27.5f,117),(18,102),
             (18,69),(27.1f,55),(27.5f,55),(27.5f,57),(19.3f,69.5f),
             (19.3f,101.5f),(27.7f,114),(27.7f,54),(27,53));
        Turn(m,(29,116),(51,106),(53.5f,103),(53.5f,120),(50.5f,122),
             (45,121.3f),(39,120.8f),(31,121.5f),(28,120));
        Turn(m,(24,40),(30,40),(30,38.5f),(49,38.5f),(53,41),(54,46),
             (51,49),(30,49),(27,47),(24,44));
        Turn(m,(27,6.4f),(28.4f,6.4f),(28.4f,31),(30,38.7f),(27.8f,40),(27,31));
        var v=new Voxels(m);
        using var holes = new Mesh(lib);
        foreach (float r in new float[]{32,40,48})
            Turn(holes,(r-3.1f,44),(r,40),(r+3.1f,44),(r,48));
        foreach (float r in new float[]{35,42,49})
            Turn(holes,(r-2.6f,117.6f),(r,115.2f),(r+2.6f,117.6f),(r,120));
        foreach (float r in new float[]{42,49})
            Turn(holes,(r-2.6f,112.3f),(r,110),(r+2.6f,112.3f),(r,114.6f));
        using var gaps=new Voxels(holes);
        v.BoolSubtract(gaps);
        using var ribs=new Mesh(lib);
        Ribbons(ribs,12,48,84,1.35f,t=>(28,30+24*Pow(1-t,1.8f),.34f*t),-.23f,.22f);
        Join(v,ribs);
        Slice(v);
        return v;
    }

    public Voxels Tubes()
    {
        using var bank=new Lattice(lib);
        for(int k=0;k<4;k++)
        {
            float r=30.5f+k*5.7f;
            int n=32+6*k;
            for(int i=0;i<n;i++)
            {
                float a=Tau*(i+.5f)/n;
                var start=Polar(r,a,5);
                var end=Polar(r,a,40);
                bank.AddBeam(start,end,1.93f,1.93f,false);
                bank.AddBeam(Polar(r,a,35),end,1.90f,2.40f,false);
            }
        }
        var v=new Voxels(bank);
        Slice(v);
        return v;
    }

    public Voxels Weave()
    {
        using var beams=new Mesh(lib);
        // A triangulated cylinder avoids sampling a large diagonal bounding
        // box for each thin cross member at small voxel spacings.
        void Bar(Vector3 a, Vector3 b, float radius)
        {
            int n = lib.fVoxelSize < .08f ? 18 : 10;
            Vector3 axis=Vector3.Normalize(b-a);
            Vector3 u=Vector3.Normalize(Vector3.Cross(axis, Vector3.UnitX));
            Vector3 w=Vector3.Cross(axis,u);
            int ia=beams.nAddVertex(a), ib=beams.nAddVertex(b);
            for(int j=0;j<n;j++)
            {
                var (sn,cs)=SinCos(Tau*j/n);
                var d=(u*cs+w*sn)*radius;
                beams.nAddVertex(a+d);
                beams.nAddVertex(b+d);
            }
            for(int j=0;j<n;j++)
            {
                int p=ib+1+j*2, q=ib+1+(j+1)%n*2;
                Quad(beams,p,q,q+1,p+1);
                beams.nAddTriangle(ia,q,p);
                beams.nAddTriangle(ib,p+1,q+1);
            }
        }
        // Crossed layers in two planes, clipped to a scalloped annulus.
        for(int j=0;j<=16;j++)
        {
            float y=1.05f+3.25f*j;
            for(int i=-12;i<=12;i++)
            {
                float x=7.6f*i+(j%2)*3.8f;
                foreach(float d in new[]{-1f,1f})
                {
                    float extent=Sqrt(55*55-y*y);
                    float start=Max(0,(-extent-x*d)/48), end=Min(1,(extent-x*d)/48);
                    if(start>=end) continue;
                    Vector3 P(float t) => new(x+d*48*t,y,62+59*t);
                    Bar(P(start),P(end),.43f);
                }
            }
        }
        for(int k=-13;k<=13;k++)
            for(int j=0;j<12;j++)
                Bar(new Vector3(k*3.8f,1,62+j*4.67f),
                    new Vector3(k*3.8f,55,62+j*4.67f),.37f);
        using var walls=new Mesh(lib);
        Turn(walls,(28.5f,56),(34,65),(40,75),(46,70),(53.7f,66),
            (53.7f,105),(28.5f,117));
        var v=new Voxels(beams);
        using var envelope=new Voxels(walls);
        v.BoolIntersect(envelope);
        return v;
    }
}
