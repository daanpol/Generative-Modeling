using PicoGK;
using System.Numerics;
using static System.MathF;

namespace GenerativeModeling;

// An original two-position liquid/liquid module. Dimensions in millimetres.
// +X runs from the hose ends to the gyroid core. The selector turns about Z.
sealed class Exchanger(Library lib)
{
    const float Axis = -51, Seat = 37, Face = 48, Deck = 32;
    public const float Period = 16, Sheet = 1.4f;
    const float Ceiling = 84;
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
            Post(l,h.X,h.Y,z,wall>0 ? Deck : Ceiling-1.5f,5.55f+wall);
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

    // The zero set separates two labyrinths. Use gradient normalisation
    // near the sheet and blend the four risers into their assigned side.
    sealed class Gyroid(bool warm) : IImplicit
    {
        const float K = Tau / Period;
        static float BlendMin(float a,float b)
        {
            const float blend=2.8f;
            float t=Max(blend-Abs(a-b),0)/blend;
            return Min(a,b)-.25f*blend*t*t;
        }

        static float Riser(float x,float y)
        {
            // Extend both plenums to the outer corners. A plain cylindrical
            // mask can strand small pockets behind a header.
            static float Square(float d) => d>0 ? d*d : 0;
            float a=Square(x-13)+Square(30-y);
            float b=Square(99-x)+Square(y+30);
            return Sqrt(Min(a,b))-7.2f;
        }

        public float fSignedDistance(in Vector3 p)
        {
            var (sx,cx)=SinCos(K*(p.X-56));
            var (sy,cy)=SinCos(K*p.Y);
            var (sz,cz)=SinCos(K*(p.Z-60));
            float g=sx*cy+sy*cz+sz*cx;
            float dx=cx*cy-sz*sx, dy=cy*cz-sx*sy, dz=cz*cx-sy*sz;
            float distance=g/(K*Sqrt(Max(1,dx*dx+dy*dy+dz*dz)));
            distance=BlendMin(distance,Riser(p.X,p.Y));
            distance=-BlendMin(-distance,Riser(p.X,-p.Y));

            // Round the four corners of the cavity. Leave the base solid
            // except for the four bores that open onto the valve manifold.
            float u=Abs(p.X-56)-43, v=Abs(p.Y)-31;
            // Stagger flat faces off both voxel grids to avoid collapsed
            // triangles at the flat-to-gyroid transitions in the STL.
            float rim=Min(Max(u,v),0)+Sqrt(Max(u,0)*Max(u,0)+Max(v,0)*Max(v,0))-8.92f;
            float envelope=Max(rim,Abs(p.Z-60)-23.92f);
            return Max(envelope,Sheet/2+(warm ? distance : -distance));
        }
    }

    public Voxels Circuit(bool warm)
    {
        using var passage=new Voxels(lib,new Gyroid(warm),new BBox3(new(1,-43,33),new(111,43,87)));
        // Open the fluid domain before subtraction so a tangency at an
        // envelope corner cannot leave a small, sealed void in the solid.
        passage.DoubleOffset(-.5f,.5f);
        var v=Plumbing(warm);
        v.BoolAdd(passage);
        return v;
    }

    // One aluminium part, with printed ribs wrapping across the crown.
    // The complete solid is exported before making the display cut.
    public Voxels Monolith(Voxels warm,Voxels cool)
    {
        using var m=new Mesh(lib);
        Panel(m,56,0,56,44,13,(Deck,0),(35,0),(36.5f,1),(82,1),
            (84,1.35f),(86,2.4f),(87.6f,4.6f),(88,7));
        var metal=new Voxels(m);
        using var ribs=new Lattice(lib);
        for(int i=0;i<8;i++)
        {
            float x=17.5f+11*i;
            Vector3 Rib(float y,float z,float s) => new(x+2.35f*Sin(s*Tau/35),y,z);
            foreach(int sign in new[]{-1,1})
            {
                var prev=Rib(0,87.6f,0);
                for(int n=1;n<=88;n++)
                {
                    float arc=Math.Clamp((n-37)/6f,0,PI/2);
                    float y=Min(n,37)+5.6f*Sin(arc);
                    float z=82+5.6f*Cos(arc)-Max(0,n-37-3*PI);
                    var next=Rib(sign*y,z,n*sign);
                    ribs.AddBeam(prev,next,1.24f,1.24f,true);
                    prev=next;
                }
            }
        }
        using var fins=new Voxels(ribs);
        metal.BoolAdd(fins);
        metal.BoolSubtract(warm);
        metal.BoolSubtract(cool);
        return metal;
    }

    public Voxels Covers(Voxels core)
    {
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
        var result=new Voxels(lid);
        using var recesses=new Voxels(pockets);
        result.BoolSubtract(recesses);

        // A virtual cut exposes the sheet on all four sides. The bottom
        // flange stays on the core, and the rest of the casing lifts off.
        using var keeper=new Mesh(lib);
        Panel(keeper,56,0,60,48,18,(30,0),(37,0),(37,9),(83,9));
        using var tool=new Voxels(keeper);
        using var removed=core.voxBoolSubtract(tool);
        core.BoolIntersect(tool);
        result.BoolAdd(removed);
        return result;
    }
}
