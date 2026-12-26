using Culture = Orbis.Flat.TownArchitecture.CultureStyle;

namespace Orbis.Flat
{
    // Shared between the district, the street and the inspected interior.
    // Eaves project in metres. Roof pitch is relative to the regional roof
    // family. Screen spacing and joinery also guide interior construction.
    internal readonly struct ResidentialStyle
    {
        internal enum Screen { Lattice, Slat, Chequer, Carved, Arch, Shutter, Mat, Beam, Glazing }
        internal enum Finish { Court, Paper, Painted, Felt, Weave, Inlay, Stone, Joinery, Panel, Garden }
        internal readonly Culture Family;
        internal readonly float Pitch,Overhang,Opening;
        internal readonly int Divisions;
        internal readonly Screen Windows;
        internal readonly Finish Rooms;
        internal readonly TownArchitecture.Pigments Paint;

        ResidentialStyle(Culture style,float pitch,float overhang,float opening,int divisions,Screen windows,Finish rooms)
        {
            Family=style;Pitch=pitch;Overhang=overhang;Opening=opening;
            Divisions=divisions;Windows=windows;Rooms=rooms;Paint=TownArchitecture.Palette(style);
        }

        internal static ResidentialStyle For(string family)=>For(TownArchitecture.StyleOf(family));

        internal static ResidentialStyle For(Culture f)
        {
            return f switch
            {
                Culture.Huaxia    =>new(f,1.03f,.62f,.99f, 5,Screen.Lattice,Finish.Court),
                Culture.Japan     =>new(f, .87f,.78f,1.1f, 7,Screen.Slat,   Finish.Paper),
                Culture.Manzhou   =>new(f,1.16f,.51f,.93f, 4,Screen.Chequer,Finish.Painted),
                Culture.Xizang    =>new(f, .89f,.22f,.84f, 3,Screen.Carved,Finish.Felt),
                Culture.Shanhai   =>new(f,1.29f,.89f,1.02f,6,Screen.Carved, Finish.Garden),
                Culture.China     =>new(f, .96f,.39f,.92f, 6,Screen.Chequer,Finish.Court),
                Culture.Aosong    =>new(f, .79f,.73f,1.07f,4,Screen.Shutter,Finish.Joinery),
                Culture.Youmu     =>new(f, .72f,.33f,.82f, 3,Screen.Mat,    Finish.Felt),
                Culture.WinterCamp=>new(f,1.18f,.42f,.78f, 4,Screen.Beam,   Finish.Felt),
                Culture.India     =>new(f, .94f,.48f,.98f, 6,Screen.Arch,   Finish.Inlay),
                Culture.Arab      =>new(f,1.09f,.31f,.85f, 7,Screen.Lattice,Finish.Inlay),
                Culture.Kosher    =>new(f, .86f,.26f,.90f, 3,Screen.Arch,   Finish.Stone),
                Culture.Persepolis=>new(f,1.19f,.34f,.99f, 5,Screen.Arch,   Finish.Inlay),
                Culture.Egypt     =>new(f, .66f,.19f,.74f, 4,Screen.Slat,   Finish.Weave),
                Culture.Swahili   =>new(f, .91f,.52f,.94f, 5,Screen.Carved, Finish.Inlay),
                Culture.Bantu     =>new(f,1.04f,.55f,.91f, 4,Screen.Mat,    Finish.Weave),
                Culture.Zulu      =>new(f,1.24f,.64f,.79f, 6,Screen.Mat,    Finish.Weave),
                Culture.Ojibwe    =>new(f, .83f,.46f,.87f, 3,Screen.Beam,   Finish.Weave),
                Culture.Aztec     =>new(f, .76f,.27f,.80f, 5,Screen.Beam,   Finish.Stone),
                Culture.Roma      =>new(f, .85f,.45f,1.03f,3,Screen.Arch,   Finish.Stone),
                Culture.Germanic  =>new(f,1.14f,.38f,.94f, 4,Screen.Beam,   Finish.Joinery),
                Culture.Viking    =>new(f, .92f,.67f,.79f, 5,Screen.Carved, Finish.Joinery),
                Culture.Slavonic  =>new(f,1.12f,.61f,.95f, 6,Screen.Carved, Finish.Painted),
                Culture.Frankish  =>new(f,1.26f,.29f,.97f, 4,Screen.Shutter,Finish.Panel),
                Culture.Western   =>new(f, .99f,.41f,1.01f,5,Screen.Chequer,Finish.Panel),
                Culture.Emperor   =>new(f,1.08f,.49f,.93f, 6,Screen.Arch,   Finish.Painted),
                Culture.ElfFancy  =>new(f,1.34f,.83f,1.06f,5,Screen.Carved, Finish.Garden),
                Culture.Corporate =>new(f, .68f,.32f,1.12f,3,Screen.Glazing,Finish.Panel),
                _                 =>new(f,1f,.36f,1f,3,Screen.Shutter,Finish.Joinery)
            };
        }

        // A tour through all twenty furnishing patterns, independent of
        // enumeration order, construction animation, weather and camera.
        internal const int RoomCount=20;
        internal static int Interior(uint key,int floor)=>
            (int)((key%RoomCount+(uint)System.Math.Max(0,floor-1)*7u)%RoomCount);
    }
}
