using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

// Original WPF vector postcards. Cached scenery, independent presentation elements.
namespace Hideout
{
    internal static class Art
    {
        [ThreadStatic] static Dictionary<string, DrawingGroup> scenes;

        public static UIElement Draw(string theme)
        {
            if (scenes == null) scenes = new Dictionary<string, DrawingGroup>();
            theme = (theme ?? "").ToLowerInvariant();
            DrawingGroup scene;
            if (!scenes.TryGetValue(theme, out scene))
            {
                scene = new DrawingGroup();
                using (DrawingContext dc = scene.Open())
                {
                    Painter p = new Painter(dc, theme);
                    switch (theme)
                    {
                        case "dust": p.Dust(); break;
                        case "mirage": p.Mirage(); break;
                        case "inferno": p.Inferno(); break;
                        case "office": p.Office(); break;
                        case "trinity": p.Trinity(); break;
                        default: p.Night(); break;
                    }
                }
                scene.Freeze();
                scenes[theme] = scene;
            }
            var canvas = new Canvas { Width = 640, Height = 300, ClipToBounds = true, IsHitTestVisible = false };
            canvas.Children.Add(new Scene(scene) { Width = 640, Height = 300 });
            return canvas;
        }
        sealed class Scene : FrameworkElement
        {
            readonly Drawing scene;
            public Scene(Drawing d) { scene = d; }
            protected override void OnRender(DrawingContext dc) { dc.DrawDrawing(scene); }
        }
        sealed class Painter
        {
            readonly DrawingContext d;
            readonly string theme;
            readonly Dictionary<string, Brush> palette = new Dictionary<string, Brush>();
            internal Painter(DrawingContext dc, string theme) { d = dc; this.theme = theme; }
            static Color Col(string c) { return (Color)ColorConverter.ConvertFromString("#" + c); }
            Brush B(string c)
            {
                Brush b;
                if (!palette.TryGetValue(c, out b))
                {
                    var v = c.Split('/');
                    b = v.Length == 1 ? (Brush)new SolidColorBrush(Col(v[0])) : new LinearGradientBrush(Col(v[0]), Col(v[1]), 90);
                    b.Freeze();
                    palette[c] = b;
                }
                return b;
            }
            void P(string c, string v) { d.DrawGeometry(B(c), null, Geometry.Parse(v)); }
            void L(string c, double w, string v) { d.DrawGeometry(null, new Pen(B(c),w), Geometry.Parse(v)); }
            void R(string c, double x,double y,double w,double h) { d.DrawRectangle(B(c),null,new Rect(x,y,w,h)); }
            void O(string c, double x,double y,double rx,double ry) { d.DrawEllipse(B(c),null,new Point(x,y),rx,ry); }
            void At(double x,double y,double s = 1, bool flip = false)
            {
                d.PushTransform(new MatrixTransform(flip ? -s : s,0,0,s,x,y));
            }
            void End() { d.Pop(); }
            void Star(double x,double y,double s,string c)
            {
                At(x,y,s);
                P(c,"M0,-12 L2,-3 9,0 2,2 0,12 -2,3 -9,0 -2,-2 Z");
                End();
            }
            void Sky(string c, double x,double y, double r)
            {
                R(c,0,0,640,300);
                O("28FFF9D4",x,y,r+16,r+16); O("38FFF3C7",x,y,r+7,r+7);
                O("FFFBD2",x,y,r,r);
                P("9CFFFDDE","M63,65 L91,57 147,57 166,49 200,49 220,58 249,58 274,65 Z M354,89 L403,87 415,81 432,81 438,78 464,78 489,87 516,89 Z M26,90 L59,89 76,81 126,81 144,89 168,90 Z");
            }
            void Birds(double x, double y, double s,string c)
            {
                At(x,y,s);
                P(c,"M-10,-5 Q-2,-5 0,0 Q4,-6 12,-5 Q5,-4 0,4 Q-3,-3 -10,-5 Z M11,9 Q16,9 18,12 Q22,6 27,7 Q22,8 18,15 Z M28,-8 Q33,-9 35,-6 Q37,-10 42,-10 Q38,-9 35,-3 Z");
                End();
            }
            void Aerial(double x,double y,double s,string c)
            {
                At(x,y,s);
                L(c,2,"M0,0 V-39 M-14,-32 L15,-36 M-10,-36 V-26 M-5,-37 V-28 M5,-38 V-29 M11,-41 V-31");
                End();
            }
            void Windows(double x,double y,int nx,int ny,double w, double h, double dx, double dy, string c,string c2)
            {
                for (int j=0; j<ny; j++)
                    for(int i=0; i<nx; i++)
                        R((i+3*j)%5 == 0 ? c2 : c,x+i*dx,y+j*dy,w,h);
            }
            void Arch(double x, double y, double s, string trim, string shadow, string wall)
            {
                At(x,y,s);
                P(trim,"M-42,0 V-69 Q-42,-98 0,-119 Q42,-98 42,-69 V0Z");
                P(shadow,"M-34,0 V-69 Q-34,-95 0,-111 Q34,-95 34,-69 V0Z");
                P(wall,"M-34,0 V-69 Q-34,-95 0,-111 L9,-106 Q-22,-92 -22,-69 V0 Z");
                R(trim,-45,-65,12,6); R(trim,33,-65,12,6);
                End();
            }
            void Crate(double x,double y,double s,bool flip,string light,string face,string edge,string side)
            {
                At(x,y,s,flip);
                P(side,"M-124,-2 L65,-8 121,20 V165 H-124 Z");
                P(face,"M-124,-2 L54,12 V165 H-124Z");
                P(edge,"M-112,10 L37,22 V139 H-112Z");
                P(face,"M-110,17 L33,28 V130 H-110 Z");
                P(side,"M-84,16 L-81,16 V130 H-84Z M-48,19 L-45,19 V130 H-48Z M-9,22 L-6,22 V130 H-9Z");
                P("41180F25","M-112,16 L30,27 30,33 -112,22Z M-111,104 L7,25 32,27 -110,130Z");
                P(face,"M-111,101 L-1,20 26,22 -111,123 Z M65,26 L109,31 V137 H65Z");
                P(light,"M-124,-2 L-55,-16 121,4 54,12Z M-110,101 L-2,20 5,20 -110,105Z M-124,-2 L54,12 V16 L-124,2 Z");
                P(side,"M70,34 L103,38 V137 H70Z M54,12 L121,4 V24 L54,32 Z");
                P(face,"M54,12 L121,4 V8 L54,16 Z M62,86 L113,43 V57 L62,103Z");
                P(edge,"M-125,-3 L-95,-1 V16 L-110,15 V32 L-125,31Z M27,10 L54,12 V46 L37,44 V25 L27,24 Z");
                P(side,"M54,12 L79,9 V23 L67,25 V42 L54,46 Z");
                P(light,"M-125,-3 L-95,-1 -95,2 -125,0 Z M27,10 L54,12 79,9 79,12 54,15 27,13Z");
                O(side,-117,6,2.4,2.4); O(side,45,21,2.4,2.4);
                P(light,"M-31,48 L-19,49 -32,73 -44,72Z M-14,49 L-2,50 -15,74 -27,73Z M3,50 L15,51 2,75 -10,74Z");
                End();
            }
            void Hide(double x, double y, double s, bool flip, string light, string face, string edge, string side)
            {
                At(x,y,s,flip);
                const string fur="10131E", sheen="282B3D", eye="E7FF4C";
                P(fur,"M61,23 Q136,3 124,-47 C119,-63 147,-62 149,-41 Q161,17 94,42Z");
                P(sheen,"M125,-44 C118,-65 149,-59 149,-39 L138,-34 142,-45 132,-40Z");
                var tilt=new RotateTransform(theme=="inferno" ? -6 : theme=="mirage" ? 8 : theme=="trinity" ? -3 : 4,0,-36);
                d.PushTransform(tilt);
                P(fur,"M-92,-30 Q-93,-45 -82,-63 L-90,-124 Q-90,-130 -84,-127 L-36,-99 Q-10,-106 23,-99 L67,-128 Q73,-131 73,-124 L70,-64 Q80,-46 76,-29 L87,-34 79,-17 92,-16 Q82,0 60,14 L62,36 -66,30 -68,10 Q-90,1 -103,-16 L-94,-16 -106,-34 Z");
                P(sheen,"M-84,-119 L-45,-96 Q-59,-92 -77,-72 Z M64,-119 L63,-75 Q52,-90 32,-96Z M-46,-88 Q-25,-100 11,-97 L-6,-94 -2,-89 -23,-91 -19,-85 Z");
                P("F08D70","M-83,-116 L-57,-96 Q-72,-90 -76,-83Z M63,-115 L60,-85 43,-96Z");
                P("4E4656","M-76,-82 L-80,-94 -73,-90 -74,-101 -65,-95 -56,-99Z M43,-96 L55,-102 53,-96 60,-100 61,-85 Z");
                if(theme=="office")
                {
                    O("EBFAFF",-20,-129,16,16);
                    P("BB363C","M-60,-94 Q-51,-121 -21,-121 Q14,-122 32,-93Z");
                    P("FC5F43","M-60,-94 Q-51,-121 -21,-121 L-36,-113 -22,-115 -43,-92 Z");
                    P("F0FAFF","M-66,-97 Q-21,-110 34,-96 L37,-82 Q-22,-94 -67,-83Z");
                }
                if(theme=="trinity")
                {
                    P("8DCA32","M-17,-96 Q17,-136 51,-110 Q30,-84 -17,-96Z");
                    P("418B3E","M-26,-89 L51,-110 Q28,-87 -14,-96Z");
                    L("438E37",3,"M-18,-96 Q-36,-116 -54,-109");
                }
                for(int i=0;i<2;i++)
                {
                    At(i==0 ? -46 : 23,-46);
                    if(theme=="mirage" && i==1)
                        P(eye,"M-21,6 Q-3,-25 22,-2 L10,-1 19,6 Q-2,-2 -21,10Z");
                    else
                    {
                        double gaze=theme=="trinity"? 7 : theme=="inferno" ? -3 : -6;
                        O(eye,0,0,23,24);
                        O("090D18",gaze,-1,theme=="inferno"?12:7,17);
                        O("FAFFE8",gaze-4,-10,3,3);
                        if(theme=="custom") Star(3,0,1.1,"FAFFE8");
                    }
                    End();
                }
                L("FFF2C9",2,"M-73,-26 L-110,-34 M-72,-20 L-115,-19 M-70,-15 L-100,-8 M52,-24 L95,-33 M53,-18 L101,-18 M52,-13 L91,-5");
                End();
                Crate(0,0,1,false,light,face,edge,side);
                P(fur,"M-65,-17 L-24,-17 53,-17 51,0 -62,-9 Z");
                d.PushTransform(tilt);
                P("FCA385","M-18,-29 Q-12,-32 -6,-29 L-12,-23 Z");
                if (theme=="inferno") P("FA7F7B","M-15,-21 L-5,-21 Q-9,-6 -13,-11Z");
                L("B7A8A3",1.6,"M-12,-24 Q-16,-18 -22,-21 M-12,-24 Q-9,-18 -2,-21");
                End();
                P(fur,"M-79,-2 C-77,-28 -38,-20 -41,1 C-41,14 -54,17 -60,13 Q-79,16 -79,-2Z M22,4 C21,-19 56,-17 59,7 Q61,24 45,21 Q21,22 22,4Z");
                L(sheen,3,"M-68,12 Q-71,6 -69,3 M-56,13 Q-59,8 -56,4 M34,20 Q31,13 34,9 M46,21 Q43,14 46,10");
                P(eye,"M-122,-85 L-142,-110 -131,-115 -117,-89 Z M-135,-74 L-158,-82 -154,-92 -133,-80Z");
                Star(103,-85,1.05,"FFFEDE");
                End();
            }
            internal void Dust()
            {
                Sky("2985B9/FFEAAF",325,71,35);
                P("CC9881","M94,199 V114 H230 V91 H264 V122 H345 V100 H360 V109 H445 V88 H552 V241 H94 Z");
                // Painted skyline above a terracotta gateway.
                R("F4BF75",386,43,29,84); R("C9825F",405,43,10,84);
                R("AB5D47",382,40,37,5);
                P("DA7956","M386,40 Q385,29 400,21 Q415,29 415,40Z");
                P("FFD887","M386,40 Q385,29 400,21 L395,39Z");
                L("84443A",2,"M400,24 V11");
                R("8D4741",395,56,5,17); Windows(279,130,6,2,10,14,18,26,"995245","F6B76E");
                P("EFA45A/FFD889","M0,110 L241,90 359,109 V231 H0Z");
                P("CC7250","M229,91 L359,109 V227 H229Z");
                P("A6513E","M229,91 L359,109 V125 L229,104 Z");
                L("FFD890",6,"M162,100 L230,91 359,109");
                Arch(283,234,0.94,"F6B667","442736/9D5140","813B33");
                L("CB704E",2,"M236,145 H264 M243,152 H253 M309,191 H332 M316,197 H326");
                R("A9533E",249,230,76,5);
                P("F8BE69","M0,61 L179,49 226,66 V237 H0Z");
                P("C45C3A","M179,49 L226,66 V239 H179Z");
                P("A74A35","M175,50 L226,66 V82 L175,62Z M113,64 L180,59 V68 L113,78 Z");
                L("FFE29B",7,"M31,56 L179,46 229,64");
                Aerial(156,50,.82,"713635"); Aerial(304,104,.55,"833D38");
                R("9D4834",191,101,18,45);
                R("6A3331",192,102,11,41);
                R("FFE398",117,100,44,47);
                R("4B3331",121,105,33,39);
                Windows(124,106,4,1,2,37,8,1,"AF7049","AF7049");
                P("96412E/C86B3E","M0,0 H62 L110,19 V246 H0Z");
                P("F7AE56","M0,0 H18 L24,46 48,54 48,133 0,125 Z");
                P("8F4534","M0,84 L90,80 108,101 156,99 178,129 178,238 H0 Z");
                P("522937","M0,134 L124,137 124,239 H0 Z");
                P("F99C51","M0,111 L158,120 124,141 -3,138Z");
                P("CC5936","M0,111 L27,113 -3,136Z M43,114 L70,115 39,139 12,138Z M89,116 L115,118 83,140 57,139Z M135,119 L158,120 124,141 100,140 Z");
                R("96533D",107,140,5,92);
                Windows(14,148,4,1,15,31,20,1,"673032","864039");
                R("4D2835",7,162,89,4);
                R("A75B36",143,167,30,7);
                R("6B3031",153,175,20,5);
                R("B95B3B",217,172,9,6);
                R("B95B3B",183,208,15,6);
                R("FED67C",121,79,20,6);
                R("D88843",142,86,15,6);
                P("985045","M480,215 V85 L566,47 639,52 V228Z");
                P("FFCC6B","M473,85 L567,43 640,47 V225 H565 V57 L473,93Z");
                P("AF4C37","M544,71 L640,2 V247 H544Z");
                P("75343B","M555,101 L586,83 V130 L555,142Z M598,76 L636,54 V112 L598,125Z");
                P("FFAA58","M548,140 L587,125 V132 L548,147Z M594,124 L640,110 V117 L594,131Z");
                L("432F39",2.3,"M-19,1 Q122,82 248,-9 M410,-17 Q514,96 653,11 M440,-10 Q506,79 651,17");
                Birds(243,38,1,"533B3C");
                P("F6BD6F/EA8544","M0,244 L225,227 640,223 V300 H0Z");
                P("C26843","M0,221 L171,232 54,248 206,269 164,300 H0Z M342,230 H640 V300 H227 L362,257 328,249 449,244 Z");
                P("FFE4A3","M165,250 L300,241 276,246 Z M229,263 L320,250 287,259 Z M170,279 L201,272 206,274 Z M178,236 L241,232 218,236Z");
                Crate(68,195,.69,false,"FFCA74","BB633A","844338","5B3137");
                Crate(625,183,.77,true,"FFC06D","B85734","843734","642F35");
                Hide(451,235,1.12,false,"FFDF7B","E78536","A64B2A","623137");
            }
            void Palm(double x,double y,double s,string trunk,string leaf)
            {
                At(x,y,s);
                P(trunk,"M-26,200 Q30,88 -5,-3 Q44,80 1,200Z");
                P(leaf,"M0,0 Q-66,-33 -107,44 L-78,17 -80,25 -60,13 -61,20 -37,8 -42,17Z M-2,3 Q-51,-70 -117,-24 L-87,-31 -90,-25 -63,-24 -69,-20 -49,-18 -52,-16Z M0,4 Q-34,-49 -15,-81 L-18,-57 -10,-64 -13,-45 -4,-53Z M1,2 Q40,-77 103,-34 L64,-39 72,-33 40,-23 47,-23 28,-11Z M-4,2 Q77,-42 113,38 L83,16 85,24 54,6 61,14 33,5 37,10Z M0,0 Q57,1 52,68 L40,44 42,55 22,22 22,31Z M0,2 Q-52,0 -54,80 L-41,49 -38,55 -24,31 -23,38Z");
                End();
            }
            internal void Mirage()
            {
                Sky("DF6D8E/FFCE6A",371,82,53);
                P("CE6069","M0,208 V111 H187 V87 H251 V115 H325 V105 H366 V117 H432 V86 H597 V220Z");
                Palm(337,91,.44,"AD4D5C","A74A5A"); Palm(272,87,.52,"A94159","AC4155");
                P("FFAD66","M0,113 L134,63 321,134 V219 H0 Z");
                P("C54753","M0,113 L134,63 V222 H0Z");
                P("EE735C","M134,63 L321,134 V144 L134,81Z");
                P("63305A","M0,0 L111,32 V214 H0Z");
                P("8A3A59","M0,9 L107,39 V55 L0,25Z M0,86 L121,99 V128 L0,119 Z");
                Birds(276,40,.95,"7C3952");
                R("EB715B",315,130,325,98);
                R("FFB876",309,126,238,9);
                P("DF5460","M309,135 H490 V148 H326Z");
                for(int i=0;i<4;i++) Arch(349+i*56,218,.67,"FFBC7B","7F3859/AB4052","BF4951");
                P("FF935D","M518,86 L640,40 V248 L518,232Z");
                P("FFA765/DB5361","M0,223 L518,213 640,239 V300 H0Z");
                P("AD3D5B","M640,222 L403,233 531,242 292,292 330,300 H640Z");
                P("FFE090","M430,227 L482,220 490,223Z M377,232 L418,226 410,230Z M375,248 L481,234 427,246 Z");
                Palm(494,51,1.02,"652C50","51274D"); Palm(579,88,.76,"843353","833455");
                Palm(162,51,.79,"7F3354","883458");
                P("6B2653","M534,300 L479,263 526,265 488,241 562,263 535,214 581,239 562,176 599,211 601,153 640,116 V300 Z");
                P("301E3B","M531,300 L505,285 564,287 519,264 587,274 559,236 597,261 578,210 619,239 640,186 640,300Z");
                Crate(42,196,.72,true,"FFAE64","C04E54","8B3851","4D2649");
                Hide(216,238,1.11,true,"FFD874","EB7752","B73F50","763052");
            }
            void Cypress(double x,double y,double s)
            {
                At(x,y,s);
                P("395342","M0,0 Q-31,-6 -6,-119 L2,-157 9,-118 Q33,-13 11,0Z");
                P("838632","M1,-155 L9,-118 14,-88 8,-98 17,-59 5,-74 14,-31 1,-42 -1,-9 -5,-87Z");
                End();
            }
            internal void Inferno()
            {
                Sky("58BFAF/FFE596",347,65,40);
                P("90994D","M0,132 L97,104 186,124 226,98 295,109 399,87 499,117 V226 H0Z");
                Cypress(328,191,.74); Cypress(356,191,.60);
                R("FFF5C4",237,45,52,158); R("D68E5C",273,45,16,158);
                P("A4412E","M228,47 L261,9 297,47 Z M229,84 H296 L289,91 H236Z");
                P("DE6930","M228,47 L261,9 270,47 Z");
                L("705739",2,"M261,11 V1 M256,5 H266");
                R("694238",244,56,8,20); R("694238",260,56,8,20); R("955433",279,56,6,20);
                R("EFC372",185,155,236,68);
                P("C75229","M180,157 L241,124 362,125 429,157Z");
                P("FDDB9D","M0,0 H65 L178,77 V225 H0Z");
                P("F7B644","M0,0 H64 V243 H0Z");
                P("B64924","M43,0 H85 L194,77 178,85Z");
                P("B76137","M68,0 L184,81 175,95 63,23Z");
                R("544337",88,86,39,58);
                Windows(69,87,2,1,17,58,60,1,"436753","436753");
                for(int i=0;i<7;i++) { R("284C3E",71,92+i*7,13,3); R("284C3E",131,92+i*7,13,3); }
                P("FBF6D6","M0,140 L178,154 229,180 0,171Z");
                P("D53E2A","M0,140 L36,143 84,174 43,173Z M68,145 L94,147 150,177 117,176Z M125,149 L154,152 203,179 180,178Z");
                P("734332","M0,171 L229,180 189,191 V228 H0Z");
                R("55322C",165,192,6,43); R("432B28",85,190,42,46);
                Arch(263,219,.39,"FFF5CA","774139","BF6A37");
                Windows(295,169,3,1,17,25,28,1,"BF632B","AF4A29");
                Windows(298,172,3,1,12,18,28,1,"613A34","614733");
                R("FFDD75",9,53,23,6); R("E68932",33,60,13,6);
                P("FCB448","M382,88 L535,0 H640 V244 H382Z");
                P("CB672A","M376,93 L522,0 H573 L390,116Z");
                P("813B29","M360,90 L511,0 H537 L382,101Z");
                Windows(449,96,3,1,37,56,78,1,"723727","723727");
                Cypress(577,245,1.51); Cypress(622,242,1.26);
                L("58392F",1.6,"M88,10 Q280,128 527,-12");
                for(int i=0;i<9;i++)
                {
                    double t=.09+i*.089, a=1-t;
                    At(a*a*88+2*a*t*280+t*t*527,a*a*10+2*a*t*128-t*t*12,1);
                    d.PushTransform(new RotateTransform(30-64*t));
                    P(new string[] {"CB3825","FFF8CF","2B8272"}[i%3],"M-10,0 H10 L-1,22Z");
                    End(); End();
                }
                P("FAE4A3/DA984C","M0,237 L278,217 640,233 V300 H0Z");
                P("AD633E","M0,224 L201,234 40,265 134,284 102,300 H0Z M296,217 L640,230 V300 H248 L420,257 381,233Z");
                P("FFEBBD","M146,282 L263,252 234,265Z M196,250 L273,234 264,241Z M241,279 L339,248 287,271Z");
                for(int i=0;i<4;i++)
                {
                    At(i*36,220+i*6,1);
                    P("516127","M-12,65 L-16,2 1,17 8,-2 16,25 31,-9 27,56Z");
                    O("E33724",8,0,10,9); O("F57727",19,6,9,7); O("AF271B",1,11,8,7);
                    P("A4482A","M-22,32 H31 L27,82 H-16Z"); R("EC873C",-24,29,58,9);
                    End();
                }
                Hide(455,237,1.10,false,"FFE290","E59235","AD5328","693524");
            }
            void Pine(double x,double y,double s,string c,string snowy)
            {
                At(x,y,s);
                R(c,-6,-105,12,105);
                for(int i=2;i>=0;i--)
                {
                    At(0,-165+i*43,.7+i*.3);
                    P(c,"M0,0 L-51,76 -22,70 -25,79 15,70 12,77 53,77 Z");
                    P(snowy,"M0,0 L-40,59 -21,50 -22,58 0,50 7,55 13,50 36,54Z");
                    End();
                }
                End();
            }
            internal void Office()
            {
                R("3765A4/C7E5EF",0,0,640,300);
                O("E0FFFC",269,64,43,43);
                R("6087AD",143,100,211,132);
                Windows(164,112,6,6,19,12,31,19,"8BC1D8","FFD988");
                P("294B7C","M0,0 H96 L212,50 V246 H0Z");
                P("466997","M91,0 L212,50 V246 H91Z");
                d.PushTransform(new MatrixTransform(1,.34,0,1,101,17));
                Windows(0,0,4,3,19,31,26,39,"203D6C","79AFD8");
                End();
                Windows(11,14,2,4,29,36,36,45,"142F57","FAC79B");
                P("345E92","M314,83 L548,15 640,23 V227 H314Z");
                P("152C58","M548,15 L640,23 V227 H548Z");
                L("E1F6F9",9,"M311,85 L548,15 640,23 M94,-2 L216,50");
                d.PushTransform(new MatrixTransform(1,-.25,0,1,324,98));
                for(int i=0;i<3;i++) {
                    R("193967",0,i*44,212,38);
                    Windows(7,5+i*44,8,1,22,28,25,1,i==1?"FFA75E":"508EC1",i==1?"FFE4A6":"FFE592");
                    R("9ECDDB",0,i*44+34,212,4);
                }
                End();
                Pine(310,238,.68,"315280","9EC7E3");
                Pine(553,258,1.04,"19375C","91B4CF");
                Pine(624,265,1.53,"142748","699EC9");
                P("F6FAFC/85C4EA","M0,218 Q50,204 213,225 Q452,258 640,204 V300 H0Z");
                P("6899CC","M0,235 L255,241 428,270 235,300 H0Z M640,222 V300 H435 L593,269 522,249Z");
                P("EFFBF9","M407,240 Q521,217 590,234 Q510,245 407,240 M438,281 Q601,235 659,260 V300 H397Z");
                Hide(192,234,1.13,true,"BDEBF6","6598BF","3B5F95","23335D");
                P("E2F9FC","M51,237 Q68,226 115,231 L116,240 H68Z M149,232 Q178,224 218,231 L216,243 Q187,235 149,239Z M266,231 Q304,220 331,230 L319,235 268,238Z M0,272 Q89,244 160,300 H0Z");
                var rng = new Random(427);
                for(int i=0;i<135;i++)
                {
                    int x=rng.Next(640), y=rng.Next(285);
                    if(x>75 && x<309 && y>69 && y<251) continue;
                    double s=.8+rng.NextDouble()*2.3;
                    O(i%3==0 ? "7BDFFEFF" : "D7F6FFFF",x,y,s,s);
                }
            }
            void Fern(double x,double y,double s,string c)
            {
                At(x,y,s);
                P(c,"M0,0 Q-24,-2 -67,-34 Q-34,-32 -9,-14 Q-31,-41 -29,-74 Q-8,-49 -5,-25 Q-4,-74 26,-90 L7,-20 Q29,-60 61,-59 L19,-18 Q48,-32 70,-18 L12,-1Z");
                End();
            }
            internal void Trinity()
            {
                Sky("55C8B9/F6FFAF",355,66,37);
                P("539E75","M0,114 L57,82 106,119 191,92 218,122 261,99 296,127 391,95 423,106 489,78 640,123 V260 H0Z");
                for(int i=0;i<6;i++) Pine(104+i*52,222,.62+(i%3)*.12,"36866D","439466");
                P("26685A","M0,39 H108 V72 H181 V229 H0Z");
                P("FFEBAB","M103,40 L154,77 V221 H103Z");
                P("4A8566","M66,105 H320 V226 H66Z");
                P("A9BC6B","M120,111 H320 V126 H120Z M253,134 H320 V149 H253Z M213,156 H244 V212 H213Z");
                R("154D4A",141,127,71,96);
                P("F2E894","M140,133 H216 L197,149 H140Z M138,127 H219 V135 H138Z");
                R("1C4642",433,70,207,157);
                R("649159",403,71,64,152);
                R("BAD463",395,68,85,14); R("E8E795",396,67,81,4);
                R("3D8256",473,50,61,177); R("93C962",466,45,75,11);
                P("69C566","M0,211 L71,223 333,215 640,233 V300 H0Z");
                P("D6DA74","M280,216 L342,216 239,233 359,241 269,300 H96 L287,250 174,235 Z");
                P("277454","M0,209 L211,226 78,242 219,253 79,300 H0Z M640,214 L390,225 456,244 239,300 H640Z");
                P("17403F","M0,0 H316 L250,26 164,30 118,76 58,62 91,128 72,220 147,260 0,285Z M640,0 V245 L543,280 591,138 565,68 516,54 432,35 403,0Z");
                P("288054","M0,0 H264 L234,22 173,14 189,31 138,23 73,56 89,31 21,54Z M457,0 H640 V62 L585,32 531,36 534,22Z");
                L("1C5042",3,"M81,35 Q157,147 212,14 M135,19 Q185,106 261,-1 M462,9 Q514,106 599,36");
                P("4EFFFBA2","M283,0 H322 L146,251 H87Z M348,0 H361 L209,216 H185Z");
                Birds(272,36,.93,"20504A");
                Fern(77,268,1.39,"317E4B"); Fern(140,266,.85,"4E983D");
                Fern(24,300,1.62,"123437"); Fern(92,310,1.21,"195044"); Fern(623,290,2,"103F3B");
                Hide(432,236,1.12,false,"E4EA87","A3BC40","5A7C39","285443");
                Fern(315,323,.81,"204634"); Fern(609,328,1.24,"123437");
            }
            internal void Night()
            {
                R("311A69/DF71BD",0,0,640,300);
                O("49DFC6FF",439,78,61,61); O("FFF8DF",439,78,49,49);
                var rng=new Random(12);
                for(int i=0;i<53;i++)
                    Star(rng.Next(640),rng.Next(155),rng.NextDouble()*.73,"EDE7FF");
                for(int i=0;i<17;i++)
                {
                    double y=rng.Next(100,170);
                    R("6D48A5",i*40,y,39,120);
                    Windows(i*40+3,y+7,3,6,7,7,10,15,"B36AB7","FFE476");
                }
                R("35205C",520,71,83,168); Windows(531,78,3,8,13,10,23,19,"593C8F","FFBA71");
                Aerial(560,76,1,"2C1F47");
                P("251B4B","M0,68 H107 V115 H175 V228 H640 V300 H0Z");
                L("51D4E9",4,"M8,80 H94 V125 H171 M470,235 H640");
                L("493469",2,"M-5,0 Q123,87 298,-7 M467,-9 Q557,78 648,16");
                Crate(114,182,.85,false,"FFBE9F","8B60B9","4D3688","35205E");
                Crate(552,201,.77,true,"AAF4FF","655ACB","403191","302758");
                Hide(325,239,1.19,false,"C0FAFF","8F78E6","54469E","392476");
            }
        }
    }
}
