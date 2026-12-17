using PicoGK;
using System.Numerics;
using static System.MathF;

namespace GenerativeModeling;

// An original two-position liquid/liquid module. Dimensions in millimetres.
// +X runs from the hose ends to the plate pack. The selector turns about Z.
sealed class Exchanger(Library lib)
{
    const float Axis = -51, Seat = 37, Face = 48, Deck = 32;
    const int Channels = 12;
    const float Step = 4.2f, First = 35.1f, Last = First + (Channels-1)*Step;
    static readonly float Inner = 30*Sin(PI/8), Outer = 30*Cos(PI/8);
    static readonly float[] Rows = [-Outer, -Inner, Inner, Outer];
    static bool Warm(float y) => Abs(y)>20;
    static float HalfChord(float y) => Warm(y) ? Inner : Outer;
    static float Floor(float y) => Warm(y) ? 11 : 24;
    static Vector3 Fitting(float y) => new(-130, Warm(y) ? CopySign(35,y) : y, Floor(y));
    static Vector3 Header(float y) => new(Warm(y)==(y>0) ? 13 : 99, CopySign(30,y), Floor(y));
    static Vector3 Polar(int i, int n, float r, float z)
        => new(Axis+r*Cos(Tau*i/n),r*Sin(Tau*i/n),z);

    static void Post(Lattice l, float x, float y, float lo, float hi, float r, float? top=null)
        => l.AddBeam(new(x,y,lo),new(x,y,hi),r,top??r,false);

    static void Pipe(Lattice l, float r, params Vector3[] points)
    {
        for(int i=1;i<points.Length;i++) l.AddBeam(points[i-1],points[i],r,r,true);
    }

    // Loft polygonal rings, including the end caps. The perimeter goes CCW.
    static void Loft(Mesh m, int count, int levels, Func<int,int,Vector3> point)
    {
        int start=m.nVertexCount();
        for(int j=0;j<levels;j++)
            for(int i=0;i<count;i++) m.nAddVertex(point(i,j));
        for(int j=1;j<levels;j++)
            for(int i=0;i<count;i++)
            {
                int a=start+(j-1)*count+i, b=start+(j-1)*count+(i+1)%count;
                m.nAddTriangle(a,b,b+count);
                m.nAddTriangle(a,b+count,a+count);
            }
        int end=start+(levels-1)*count;
        for(int i=1;i<count-1;i++)
        {
            m.nAddTriangle(start,start+i+1,start+i);
            m.nAddTriangle(end,end+i,end+i+1);
        }
    }

    // Rounded rectangle centred at (x,y). Each profile entry insets the perimeter.
    static void Panel(Mesh m, float x,float y,float a,float b,float r,
        params (float z,float inset)[] profile)
    {
        const int steps=18;
        Loft(m,4*steps,profile.Length,(i,j)=>{
            int side=i/steps;
            float t=(side+(i%steps)/(steps-1f))*PI/2;
            var (z,inset)=profile[j];
            return new(x+(side==0||side==3?a-r:r-a)+(r-inset)*Cos(t),
                       y+(side<2?b-r:r-b)+(r-inset)*Sin(t),z);
        });
    }

    // Four pairs of fixed valve bores. Two heights let the diagonal
    // returns cross below the other circuit without joining it.
    Voxels Plumbing(bool warm, float wall=0)
    {
        using var l=new Lattice(lib);
        foreach(float y in Rows.Where(y=>Warm(y)==warm))
        {
            float x=HalfChord(y), z=Floor(y), r=4.65f+wall;
            var tail=Fitting(y);
            var h=Header(y);
            var left=new Vector3(Axis-x,y,z);
            var right=new Vector3(Axis+x,y,z);
            Pipe(l,r,tail with {X=-119},tail with {X=-88},left);
            l.AddBeam(tail with {X=wall>0?-130:-132},tail with {X=-117},r,r,false);
            if(h.X<50)
                Pipe(l,r,right,new(-13,y,z),h);
            else
                Pipe(l,r,right,new(67,y,z),h);
            foreach(var p in new[]{left,right})
                Post(l,p.X,y,z,Seat,r);
            Post(l,h.X,h.Y,z,wall>0 ? Deck : Last+1.3f,5.55f+wall);
        }
        var result=new Voxels(l);
        result.Trim(new BBox3(new(-132,-60,0),new(120,60,wall>0?Seat:90)));
        return result;
    }

    public Voxels Body()
    {
        using var casting=new Lattice(lib);
        Post(casting,Axis,0,6,36,39,41);
        Post(casting,Axis,0,30,44,43);
        Post(casting,Axis,0,43.5f,49.5f,42.5f);
        Post(casting,Axis,0,49.4f,50,42.5f,42);
        for(int i=0;i<8;i++)
            Post(casting,Polar(i,8,42,0).X,Polar(i,8,42,0).Y,27,50,6.6f);
        using var holes=new Lattice(lib);
        Post(holes,Axis,0,Seat,53,37.9f);
        Post(holes,Axis,0,49,53,39.2f);
        foreach(float y in Rows)
        {
            var p=Fitting(y);
            void Ring(float x,float end,float r,float r2)
                => casting.AddBeam(p with {X=x},p with {X=end},r,r2,false);
            Ring(-130,-128,6.6f,7.85f);
            Ring(-128,-126,7.85f,7.85f);
            Ring(-124,-122,7.3f,8.05f);
            Ring(-121,-119,7.3f,8.05f);
            Ring(-113,-109,9.5f,9.5f);
            Ring(-106,-99,9.7f,9.7f);
            Ring(-99,-91,9.7f,8);
        }
        // Feet straddle the lower coolant rails.
        foreach(int s in new[]{-1,1})
        foreach(float x in new[]{-62f,89f})
        {
            float y=s*49;
            Post(casting,x,y,0,7,9.5f);
            Pipe(casting,6,new(x,s*44,6),new(x,s*29,12));
            if(x>0) Post(casting,x,s*29,10,30,6,9);
            Post(holes,x,y,-2,18,4.1f);
        }
        using var deck=new Mesh(lib);
        Panel(deck,56,0,57,44,12,(27,3),(30,0),(Deck,0));
        var v=new Voxels(casting);
        using var plinth=new Voxels(deck);
        v.BoolAdd(plinth);
        foreach(bool warm in new[]{false,true})
        {
            using var rails=Plumbing(warm,2.7f);
            v.BoolAdd(rails);
        }
        v.Fillet(1.25f);
        using var cut=new Voxels(holes);
        v.BoolSubtract(cut);
        foreach(bool warm in new[]{false,true})
        {
            using var passages=Plumbing(warm);
            v.BoolSubtract(passages);
        }
        return v;
    }

    // A quarter turn maps the four chords to columns of the same regular
    // octagon. Left columns join the hoses, right columns close the core.
    public Voxels Bridges(float extra=0)
    {
        using var slots=new Mesh(lib);
        foreach(float y in Rows)
        {
            float r=5.1f+extra, len=HalfChord(y)+r;
            Panel(slots,Axis,y,len,r+.05f,r,(Seat-extra,0),(Face+extra,0));
        }
        return new Voxels(slots);
    }

    public Voxels Rotor()
    {
        using var l=new Lattice(lib);
        Post(l,Axis,0,Seat,Face-.5f,37.35f);
        Post(l,Axis,0,Face-.6f,Face,37.35f,36.75f);
        Post(l,Axis,0,Face-.2f,Face+1,5.4f,5);
        using var key=new Mesh(lib);
        Loft(key,6,2,(i,j)=>Polar(i,6,3.55f,Face+.7f+3*j));
        using var drive=new Voxels(key);
        var rotor=new Voxels(l);
        rotor.BoolAdd(drive);
        using var voids=Bridges(.3f);
        rotor.BoolSubtract(voids);
        return rotor;
    }

    public Voxels Hardware()
    {
        using var heads=new Lattice(lib);
        using var sockets=new Mesh(lib);
        for(int i=0;i<8;i++)
        {
            var p=Polar(i,8,42.5f,50);
            Post(heads,p.X,p.Y,50,50.9f,4.55f);
            Post(heads,p.X,p.Y,50.8f,53.8f,3.65f);
            Post(heads,p.X,p.Y,53.7f,54.2f,3.65f,3.1f);
            Loft(sockets,6,2,(k,j)=>p+new Vector3(1.96f*Cos(Tau*k/6),1.96f*Sin(Tau*k/6),2+j*4));
        }
        using var bores=new Lattice(lib);
        foreach(float y in Rows)
        {
            var p=Fitting(y);
            heads.AddBeam(p with {X=-109},p with {X=-106},8.9f,8.9f,false);
            bores.AddBeam(p with {X=-110},p with {X=-105},7.4f,7.4f,false);
        }
        var v=new Voxels(heads);
        using var cut=new Voxels(sockets);
        using var hollow=new Voxels(bores);
        v.BoolSubtract(cut);
        v.BoolSubtract(hollow);
        return v;
    }

    // Both sides of a gap follow the same herringbone surface. The common
    // phase on successive gaps leaves a continuous metal separating sheet.
    static void Gap(Mesh m, float z)
    {
        const int nx=224, ny=108;
        int start=m.nVertexCount();
        int V(int i,int j,int side) => start+2*(j*(nx+1)+i)+side;
        for(int j=0;j<=ny;j++)
        {
            float y=39.5f*(2f*j/ny-1);
            float corner=Max(0,Abs(y)-30.5f);
            float half=44+Sqrt(81-corner*corner);
            for(int i=0;i<=nx;i++)
            {
                float x=56+half*(2f*i/nx-1);
                float taper=Math.Clamp((34-Abs(x-56))/9,0,1);
                float wave=.72f*taper*Cos(Tau*(x+.72f*Abs(y))/9);
                m.nAddVertex(new(x,y,z+wave-1.30f));
                m.nAddVertex(new(x,y,z+wave+1.30f));
            }
        }
        void Quad(int a,int b,int c,int d)
        {
            m.nAddTriangle(a,b,c);
            m.nAddTriangle(a,c,d);
        }
        for(int j=0;j<ny;j++)
        for(int i=0;i<nx;i++)
        {
            int a=V(i,j,0),b=V(i+1,j,0),c=V(i+1,j+1,0),d=V(i,j+1,0);
            Quad(a,d,c,b);
            Quad(a+1,b+1,c+1,d+1);
            if(i==0) Quad(d,a,a+1,d+1);
            if(i==nx-1) Quad(b,c,c+1,b+1);
            if(j==0) Quad(a,b,b+1,a+1);
            if(j==ny-1) Quad(c,d,d+1,c+1);
        }
    }

    public Voxels Circuit(bool warm)
    {
        using var gaps=new Mesh(lib);
        for(int k=warm?0:1;k<Channels;k+=2) Gap(gaps,First+k*Step);
        using var stack=new Voxels(gaps);
        using var masks=new Lattice(lib);
        foreach(float y in Rows.Where(y=>Warm(y)!=warm))
        {
            var h=Header(y);
            Post(masks,h.X,h.Y,Deck,Last+4,8.35f);
        }
        // Slender contact lands between the pressed sheets.
        using var lands=new Mesh(lib);
        for(int j=-4;j<=4;j++)
        for(int i=-3;i<=3;i++)
        {
            float y=j*8.6f;
            float x=56+9*i+(j%2==0?0:4.5f);
            float lean=Sign(j)*1.32f;
            Loft(lands,24,2,(k,side)=>{
                float t=Tau*k/24;
                return new(x+1.24f*Cos(t)-lean*Sin(t),y+2.6f*Sin(t),side==0?Deck:Last+4);
            });
        }
        using var blocked=new Voxels(masks);
        using var contacts=new Voxels(lands);
        stack.BoolSubtract(blocked);
        stack.BoolSubtract(contacts);
        var v=Plumbing(warm);
        v.BoolAdd(stack);
        return v;
    }

    public Voxels Plates(Voxels warm,Voxels cool)
    {
        using var m=new Mesh(lib);
        var rim=new List<(float,float)> { (Deck,1.4f) };
        for(int k=0;k<Channels;k++)
        {
            float z=First+k*Step;
            rim.Add((z-2,1.32f));
            rim.Add((z-.45f,1.32f));
            rim.Add((z+.55f,0));
            rim.Add((z+1.43f,0));
            rim.Add((z+1.96f,1.32f));
        }
        rim.Add((Last+3,1.32f));
        Panel(m,56,0,56,43,11,rim.ToArray());
        var metal=new Voxels(m);
        metal.BoolSubtract(warm);
        metal.BoolSubtract(cool);
        return metal;
    }

    // Lift off the top skin and a window through the front crimp of the
    // pack. Keep the removed metal so the assembled view closes it exactly.
    public Voxels Covers(Voxels plates)
    {
        using var m=new Mesh(lib);
        Panel(m,56,0,57,44,12,(Last+2.6f,.3f),(Last+4,0),(Last+6,0),(Last+7,1));
        Panel(m,56,0,51,38,10,(Last+6.6f,0),(Last+8.2f,1.6f));
        using var cover=new Voxels(m);
        using var lid=new Lattice(lib);
        Post(lid,Axis,0,Face,50,37.5f);
        Post(lid,Axis,0,49.5f,53,37.5f,35.5f);
        Post(lid,Axis,0,52.4f,57,33,26);
        Post(lid,Axis,0,56.5f,59,25);
        Post(lid,Axis,0,58.4f,73,23.5f);
        Post(lid,Axis,0,72.4f,76,23.5f,21);
        Post(lid,Axis,0,75,77,15,13);
        for(int i=0;i<32;i++)
            Pipe(lid,1.18f,Polar(i,32,23.65f,59),Polar(i,32,23.65f,72));
        for(int i=0;i<12;i++)
            Pipe(lid,1.35f,Polar(i,12,25,57),Polar(i,12,34,53));
        using var pockets=new Lattice(lib);
        Post(pockets,Axis,0,47,53,5.9f);
        for(int i=-3;i<=3;i++)
        {
            float x=49+9*i;
            Pipe(pockets,2.1f,new(x,-29,Last+8.6f),new(x+14,0,Last+8.6f),new(x,29,Last+8.6f));
        }
        foreach(float y in Rows)
        {
            var h=Header(y);
            Post(lid,h.X,h.Y,Last+6,Last+9,8.5f,8);
            Post(pockets,h.X,h.Y,Last+8,Last+11,5.6f);
        }
        var result=new Voxels(lid);
        result.BoolAdd(cover);
        using var recesses=new Voxels(pockets);
        result.BoolSubtract(recesses);

        using var window=new Mesh(lib);
        Panel(window,56,-51,43,13,6,(33,3),(36,0),(77,0),(80,3));
        Panel(window,56,0,60,48,8,(Last+.1f,0),(Last+5,0));
        using var tool=new Voxels(window);
        using var removed=plates.voxBoolIntersect(tool);
        plates.BoolSubtract(tool);
        // Remove sub-voxel specks at tangencies between the window and the pressed sheets.
        removed.Smoothen(.55f*lib.fVoxelSize);
        result.BoolAdd(removed);
        return result;
    }
}
