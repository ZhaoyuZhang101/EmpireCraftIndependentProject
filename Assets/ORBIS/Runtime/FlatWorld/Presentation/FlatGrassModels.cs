using System.Collections.Generic;
using UnityEngine;

namespace Orbis.Flat
{
    internal static class FlatGrassModels
    {
        internal const int SimpleMeadow=6,SimpleBank=18;

        // Numeric blade data only. Every presenter creates and releases
        // its own GPU mesh, including the original generated normals.
        internal sealed class Shape
        {
            readonly bool marsh,clump;
            readonly int variant;
            readonly List<Vector3> positions,wings;
            readonly List<Color32> colours;
            readonly List<Vector4> margins;
            readonly List<int> triangles;

            internal Shape(bool marsh,int variant,bool clump,List<Vector3> positions,List<Color32> colours,
                List<Vector4> margins,List<Vector3> wings,List<int> triangles)
            {
                this.marsh=marsh;this.variant=variant;this.clump=clump;
                this.positions=positions;this.colours=colours;this.margins=margins;
                this.wings=wings;this.triangles=triangles;
            }

            internal Mesh Upload()
            {
                var mesh = new Mesh { name = (marsh ? "Marsh sedge " : "Meadow grass ") + variant, hideFlags = HideFlags.DontSave };
                mesh.SetVertices(positions);
                mesh.SetColors(colours);
                mesh.SetUVs(0, margins);
                mesh.SetUVs(1, wings);
                mesh.SetTriangles(triangles, 0);
                mesh.RecalculateNormals();
                // Include wind and the furthest grazing cast, which share this instanced mesh.
                float radius = clump ? 4f : marsh ? 2.35f : 1.51f;
                float top = clump ? 1.10f : marsh ? .75f : .44f;
                mesh.bounds = new Bounds(Vector3.up * (top * .5f), new Vector3(2 * radius, top + .02f, 2 * radius));
                return mesh;
            }
        }

        internal static Mesh Build(bool marsh,int variant,bool simple=false,bool clump=false)=>
            Prepare(marsh,variant,simple,clump).Upload();

        // Dimensions are metres. Each independently oriented blade has a raised midrib,
        // a tapered cross-section and a rooted bend evaluated by PhysicalGrass.shader.
        internal static Shape Prepare(bool marsh,int variant,bool simple,bool clump)
        {
            variant = Mathf.Clamp(variant, 0, 2);
            var positions = new List<Vector3>(72);
            var colours = new List<Color32>(72);
            var margins = new List<Vector4>(72);
            var wings = new List<Vector3>(72);
            var triangles = new List<int>(210);
            var random = new System.Random(781 + variant * 887 + (marsh ? 1777 : 0));
            float Range(float a, float b) => Mathf.LerpUnclamped(a, b, (float)random.NextDouble());
            Vector3 Direction(float angle) => new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle));

            void Vertex(Vector3 position, Vector3 wing, float leftMargin, float rightMargin,
                        float flexHeight, float phase, Color colour)
            {
                positions.Add(position);
                colours.Add(colour);
                margins.Add(new Vector4(leftMargin, rightMargin, 1f / flexHeight, phase));
                wings.Add(wing);
            }

            Vector3 Blade(Vector3 root, Vector3 forward, Vector3 reach, float height, float width,
                          float flexHeight, float phase, bool spike, Color baseColour, Color tipColour, bool low=false)
            {
                int first = positions.Count;
                Vector3 right = new Vector3(-forward.z, 0, forward.x);
                float twist = Range(-.68f, .68f), fold = Range(.27f, .52f);
                float arch = spike ? .03f : Range(.12f, .40f);
                if(low)arch=1.62f;
                int rows = (simple ? 2 : 3) - (low ? 1 : 0);
                for (int row = 0; row < rows; ++row)
                {
                    float t = row == 0 ? 0 : simple ? .53f : row == 1 ? .42f : .76f;
                    float halfWidth = width * (row == 0 ? (spike ? .34f : .65f) : row == 1 ? 1f : .66f);
                    Vector3 center = root + Vector3.up * (height * t * (1 + arch * (1 - t))) + reach * (t * (.22f + .78f * t));
                    float s = Mathf.Sin(twist * t), c = Mathf.Cos(twist * t);
                    Vector3 side = (right * c + forward * s) * halfWidth;
                    Vector3 ridge = (forward * c - right * s) * (halfWidth * fold);
                    Color colour = Color.Lerp(baseColour, tipColour, t);
                    Vertex(center - side, -side - ridge, 0, 2 * halfWidth, flexHeight, phase, colour);
                    Vertex(center + ridge, Vector3.zero, halfWidth, halfWidth, flexHeight, phase, colour);
                    Vertex(center + side, side - ridge, 2 * halfWidth, 0, flexHeight, phase, colour);
                    if (row == 0) continue;
                    int old = first + (row - 1) * 3;
                    for (int edge = old; edge < old + 2; ++edge)
                    {
                        triangles.Add(edge); triangles.Add(edge + 1); triangles.Add(edge + 3);
                        triangles.Add(edge + 1); triangles.Add(edge + 4); triangles.Add(edge + 3);
                    }
                }
                Vector3 tip = root + reach + Vector3.up * height;
                int end = positions.Count;
                Vertex(tip, Vector3.zero, 0, 0, flexHeight, phase, tipColour);
                triangles.Add(end - 3); triangles.Add(end - 2); triangles.Add(end);
                triangles.Add(end - 2); triangles.Add(end - 1); triangles.Add(end);
                return tip;
            }

            float heading = Range(0, Mathf.PI * 2);
            Vector3 sweep = Direction(heading + 1.13f);
            // Crossing the two sides of the culm keeps a solid stalk even
            // edge-on. The spike starts inside it and shares its bend and phase.
            void Culm(Vector3 foot, Vector3 axis, Vector3 bend, float height, float head,
                      float width, float phase, Color baseColour, Color tipColour)
            {
                for (int face = 0; face < 2; face++)
                {
                    Vector3 wing = (face == 0 ? axis : new Vector3(-axis.z,0,axis.x)) * width;
                    for (int row = 0; row < 3; row++)
                    {
                        float t = .5f * row;
                        Vector3 center = foot + Vector3.up * (height * t) + bend * (t * (.22f + .78f * t));
                        Color colour = Color.Lerp(baseColour,tipColour,t);
                        int n = positions.Count;
                        Vertex(center - wing,-wing,0,2 * width,height + head,phase,colour);
                        Vertex(center + wing,wing,2 * width,0,height + head,phase,colour);
                        if (row == 0) continue;
                        triangles.Add(n - 2); triangles.Add(n - 1); triangles.Add(n);
                        triangles.Add(n - 1); triangles.Add(n + 1); triangles.Add(n);
                    }
                }
            }

            // One wildflower among the dry forms. Its centre coincides with
            // the stem tip even in gusts. Half-alpha marks seasonal colour.
            void Flower(Vector3 centre,float flexHeight,float phase)
            {
                float radius=Range(.088f,.108f), turn=Range(-.5f,.5f);
                int start=positions.Count;
                Vertex(centre,Vector3.zero,radius,radius,flexHeight,phase,new Color(.94f,.52f,.105f,.5f));
                for(int i=0;i<10;i++)
                {
                    bool outer=(i&1)==0;
                    var wing=Direction(phase+turn+i*Mathf.PI*.2f)*(radius*(outer?1:.43f));
                    var tip=centre+wing+Vector3.up*(outer ? .05f : .023f);
                    var colour=outer?new Color(1,.949f,.772f,.5f):new Color(.916f,.737f,.324f,.5f);
                    Vertex(tip,wing,0,2*radius,flexHeight,phase,colour);
                    triangles.Add(start);triangles.Add(start+1+(i+1)%10);triangles.Add(start+1+i);
                }
            }

            // Low fans, upright reeds and arching grasses grow in small colonies.
            // Their ground contacts, stems and tips are common to both LODs.
            if (clump)
            {
                bool fan = variant == 0, upright = variant == 1;
                int shoots = fan ? 3 : marsh ? 4 : 3;
                float stature = marsh ? (fan ? .59f : upright ? .925f : .685f)
                                      : (fan ? .38f : upright ? .56f : .445f);
                float spread = (fan ? .94f : upright ? .42f : .74f) * (marsh ? 1 : 1.32f);
                Color bottom = marsh ? new Color(.215f,.337f,.168f) : new Color(.29f,.365f,.128f);
                Color tips = marsh ? (fan ? new Color(.56f,.755f,.478f) : upright ? new Color(.65f,.784f,.345f) : new Color(.755f,.786f,.405f))
                                  : (fan ? new Color(.67f,.753f,.286f) : upright ? new Color(.832f,.747f,.339f) : new Color(.718f,.804f,.364f));
                for (int k = 0; k < shoots; k++)
                {
                    float angle = heading + k * 2.39996f + Range(-.28f,.28f);
                    var foot = k == 0 ? Vector3.zero : Direction(angle) * Range(.16f,.345f);
                    float size = k == 0 ? 1 : Range(.52f,.92f);
                    float stem = stature * size;
                    int leaves = k == 0 ? 7 : fan ? 5 : 4;
                    for (int j = 0; j < leaves; j++)
                    {
                        var dir = Direction(angle + j * 2.39996f + Range(-.48f,.48f));
                        var at = foot + dir * Range(.015f,.047f);
                        float height = stem * Range(fan ? .44f : .53f,.97f);
                        float width = Range(.054f,.089f) * (fan ? 1.06f : upright ? .82f : .94f);
                        float reach = spread * Range(.54f,1.28f);
                        float light = Range(.87f,1.11f);
                        var shade = bottom * light;
                        var sun = tips * light;
                        shade.a = sun.a = 0;
                        // Fold a few old outer leaves back towards the ground.
                        // A short blade needs one fewer row, leaving room for
                        // the seasonal head without enlarging either mesh.
                        bool low=!marsh && k==0 && (j==1 || (!upright && j==5));
                        if(low)
                        {
                            var age=fan?new Color(.705f,.612f,.245f,0):new Color(.769f,.563f,.234f,0);
                            Blade(at,dir,dir*(fan ? .363f : upright ? .293f : .347f),j==1 ? .033f : .047f,
                                width,height,angle+j,false,shade,age,true);
                        }
                        else
                            Blade(at,dir,(dir * reach + sweep * .13f) * height,height,width,height,angle + j,false,shade,sun);
                    }
                    if (fan || (k != 0 && !(marsh && upright && k == 2))) continue;
                    var axis = Direction(angle);
                    var bend = (axis * (upright ? .07f : .26f) + sweep * .10f) * stem;
                    float head = marsh ? (upright ? .147f : .11f) : (upright ? .101f : .064f);
                    Culm(foot,axis,bend,stem,head,marsh ? .019f : .015f,angle,
                        new Color(.35f,.454f,.21f,0),new Color(.736f,.708f,.38f,0));
                    if(!marsh && variant==2)
                    {
                        Flower(foot+Vector3.up*stem+bend,stem+head,angle);
                        continue;
                    }
                    float overlap = .055f;
                    var collar = foot + Vector3.up * (stem - overlap) + bend * (1 - 1.39f * overlap / stem);
                    var spike = bend * (1.39f * (head + overlap) / stem);
                    var husk = marsh && upright ? new Color(.405f,.236f,.115f,1) : new Color(.65f,.505f,.247f,1);
                    var grain = marsh && upright ? new Color(.786f,.512f,.24f,1) : new Color(.922f,.837f,.532f,1);
                    Blade(collar,axis,spike,head + overlap,marsh ? .042f : .033f,stem + head,angle,true,husk,grain);
                }
            }
            int count = clump ? 0 : (simple ? 4 : 5) + (variant == 2 ? 1 : 0);
            for (int blade = 0; blade < count; ++blade)
            {
                bool flowering = marsh && variant == 1 && blade == 0;
                Vector3 outward = Direction(heading + blade * 2.39996f + Range(-.46f, .46f));
                Vector3 root = outward * Range(.008f, marsh ? .045f : .036f);
                float height = marsh ? Range(.42f, .65f) : Range(.25f, .42f);
                if (flowering) height = Range(.54f, .59f);
                float head = flowering ? Range(.070f, .102f) : 0;
                float width = flowering ? .017f : Range(.021f, marsh ? .036f : .032f);
                float spread = flowering ? .17f : marsh ? Range(.24f, .55f) : Range(.38f, .79f);
                Vector3 reach = (outward * spread + sweep * Range(.06f, .18f)) * height;
                float phase = Range(0f, Mathf.PI * 2f);
                float shade = Range(.91f, 1.08f);
                Color lower = marsh ? new Color(.28f, .365f, .23f) : new Color(.32f, .395f, .215f);
                Color upper = marsh ? new Color(.475f, .535f, .31f) : new Color(.52f, .565f, .29f);
                lower *= shade; upper *= shade;
                lower.a = upper.a = 0; // Leaf and seed tissue respond differently to moisture and snow.
                Vector3 end = Blade(root, outward, reach, height, width, height + head, phase, false, lower, upper);
                if (flowering)
                {
                    // The culm runs up inside the spike. Their junction stays solid even when a
                    // grazing view filters out the thinnest portion of the stalk.
                    float overlap = .040f;
                    Vector3 collar = end - Vector3.up * overlap - reach * (1.78f * overlap / height);
                    Blade(collar, outward, reach * .22f, head + overlap, .019f, height + head, phase, true,
                          new Color(.40f, .345f, .225f, 1), new Color(.55f, .47f, .31f, 1));
                }
            }

            if(!simple && !clump)
            {
                // Young blades share the established root's visibility and wind.
                // They add a low skirt, not more sites, colliders or draw groups.
                for(int shoot=0;shoot<(variant==0?3:4);shoot++)
                {
                    var dir=Direction(heading+1.82f+shoot*2.39996f);
                    float height=marsh?Range(.16f,.29f):Range(.082f,.16f);
                    var root=dir*Range(.044f,.087f);
                    Blade(root,dir,(dir*.74f+sweep*.19f)*height,height,Range(.017f,.028f),height,shoot,
                          false,new Color(.248f,.302f,.138f,0),new Color(.508f,.605f,.297f,0));
                }
                if(!marsh && variant==2)
                {
                    // Keep every petal and the stalk on the very same flexible
                    // axis. The half-alpha pigment marks seasonal flowers.
                    const float height=.326f;
                    var dir=Direction(heading-.72f);
                    var end=Blade(dir*.039f,dir,dir*.034f,height,.013f,height,heading,true,
                        new Color(.28f,.345f,.14f,0),new Color(.56f,.61f,.28f,0));
                    for(int k=0;k<5;k++)
                    {
                        var outwards=Direction(heading+k*1.256637f);
                        Blade(end-Vector3.up*.008f,outwards,outwards*.056f,.027f,.018f,height,heading,true,
                            new Color(.99f,.67f,.18f,.5f),new Color(.98f,.911f,.75f,.5f));
                    }
                }
                if(marsh && variant==2)
                {
                    var dir=Direction(heading+.11f);
                    for(int k=0;k<2;k++)
                    {
                        float height=.503f+.092f*k;
                        var end=Blade(dir*(k>.5f?.045f:-.046f),dir,dir*.029f,height,.014f,height+.107f,k,true,
                            new Color(.28f,.367f,.165f,0),new Color(.633f,.661f,.298f,0));
                        Blade(end-Vector3.up*.018f,dir,dir*.014f,.127f,.028f,height+.107f,k,true,
                            new Color(.352f,.21f,.111f,1),new Color(.626f,.409f,.218f,1));
                    }
                }
            }
            return new Shape(marsh,variant,clump,positions,colours,margins,wings,triangles);
        }
    }
}
