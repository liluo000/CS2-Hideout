using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Hideout
{
    // Original 640 x 190 squad banner. No external resources are loaded.
    internal static class BotArt
    {
        [ThreadStatic] static DrawingGroup scene;
        public static UIElement Draw()
        {
            if (scene == null)
            {
                var group = new DrawingGroup();
                using (var dc = group.Open()) new Paint(dc).Compose();
                group.Freeze();
                scene = group;
            }
            var canvas = new Canvas { Width=640, Height=190, ClipToBounds=true, IsHitTestVisible=false };
            canvas.Children.Add(new Poster(scene) { Width=640, Height=190 });
            return canvas;
        }
        sealed class Poster : FrameworkElement
        {
            readonly Drawing art;
            public Poster(Drawing image) { art=image; }
            protected override void OnRender(DrawingContext dc) { dc.DrawDrawing(art); }
        }
        sealed class Paint
        {
            readonly DrawingContext d;
            readonly Dictionary<string,Brush> colors = new Dictionary<string,Brush>();
            public Paint(DrawingContext dc) { d=dc; }
            static Color ColorOf(string c) { return (Color)ColorConverter.ConvertFromString("#"+c); }
            Brush B(string c)
            {
                Brush brush;
                if (!colors.TryGetValue(c,out brush))
                {
                    var a=c.Split('/');
                    brush = a.Length==1 ? (Brush)new SolidColorBrush(ColorOf(a[0])) :
                        new LinearGradientBrush(ColorOf(a[0]),ColorOf(a[1]),90);
                    brush.Freeze(); colors[c]=brush;
                }
                return brush;
            }
            void P(string c,string v) { d.DrawGeometry(B(c),null,Geometry.Parse(v)); }
            void L(string c,double w,string v) { d.DrawGeometry(null,new Pen(B(c),w),Geometry.Parse(v)); }
            void R(string c,double x,double y,double w,double h,double r=0) { d.DrawRoundedRectangle(B(c),null,new Rect(x,y,w,h),r,r); }
            void O(string c,double x,double y,double w,double h) { d.DrawEllipse(B(c),null,new Point(x,y),w,h); }
            void At(double x,double y,double s,double angle=0)
            {
                var m=Matrix.Identity;
                m.Rotate(angle); m.Scale(s,s); m.Translate(x,y);
                d.PushTransform(new MatrixTransform(m));
            }
            void End() { d.Pop(); }
            void Glint(double x,double y,double size,string c)
            {
                At(x,y,size);
                P(c,"M0,-13 L2,-3 10,0 2,2 0,13 -2,3 -10,0 -2,-2Z"); End();
            }
            void Hangar()
            {
                R("253974/7AF8EA",0,0,640,190);
                P("574C99","M0,0 H312 L282,21 H142 L66,87 V190 H0Z");
                P("28336B","M0,0 H226 L198,10 H127 L39,95 V157 H0Z");
                P("71F9FF","M0,81 L75,17 H104 L28,81Z M129,0 H153 L138,9 H119Z");
                R("3958A2",48,94,318,71);
                for(int j=0;j<2;j++)
                    for(int i=0;i<12;i++) R(i%2==0?"65E7F7":"52BBDC",50+i*25,99+j*31,22,26);
                P("44CEFFFF","M119,0 H164 L38,190 H-13Z M194,0 H212 L88,190 H60Z M340,0 H397 L256,151 H204Z");
                L("6FF9FC",2,"M33,142 V93 L131,12 H173 M376,40 H239 L204,64");
                O("387DF6FF",225,110,93,93); O("397DF6FF",225,110,77,77);
                P("9C4F85/FFAC4A","M382,0 H640 V190 H296 Z");
                P("653572","M397,0 H640 V55 L559,24 H430Z");
                P("47245C","M504,0 H640 V34 L579,12 H518Z");
                P("FF9266","M592,60 L640,83 V178 H608 V100 L586,91Z");
                O("59FFC05D",448,90,96,96); O("85FFCD64",448,90,76,76);
                L("93FFE2AC",2,"M412,14 A90,90 0 0 1 528,53 M352,115 A105,105 0 0 0 381,159");
                L("F5D88A",3,"M490,10 H573 L638,37");
                for(int i=0;i<5;i++) R("F7B358",562+i*16,78,12,53);
                R("443664/1D1D42",0,136,640,54);
                P("724475","M345,137 H640 V157 H404Z");
                P("4286A8","M0,137 H321 L249,155 H0Z");
                L("775EA7",1.3,"M227,190 L291,136 M340,136 L460,190 M383,136 L592,190 M200,168 H640");
                L("BD7F8C",2.1,"M493,158 H633 M438,148 H640");
                P("C1FFF8","M295,139 H316 L304,143 H275Z M278,150 H297 L249,158Z");
                // A flash of light separates the two sides of the practice field.
                P("4D2A2051","M367,0 H397 L353,78 H374 L296,190 H265 L319,100 H299Z");
                P("FBFFBF","M369,0 H386 L342,78 H368 L285,190 H277 L329,91 H304Z");
                P("FBBA46","M386,0 H392 L349,73 H344Z M311,94 H321 L275,173Z");
                P("70FFFC","M329,22 L294,72 H288Z M311,97 L292,132 H286Z");
                Glint(146,50,.72,"EDFFFF"); Glint(299,26,.67,"E9FFFC");
                Glint(381,53,.64,"FFF7B1"); Glint(607,54,.9,"FFE9BE");
                Glint(534,126,.56,"FDE27E");
            }

            void Cat(double x,double y,double s,double tilt,bool buddy)
            {
                At(x,y,s,tilt);
                string fur=buddy?"FFC269":"10131E", shade=buddy?"DF6739":"282B3D";
                string accent=buddy?"FFEB72":"68F7F4", eye=buddy?"FFFADE":"E7FF4C";
                // Collar, headset arc and ear fur.
                P("222945","M-92,56 V43 Q-90,8 -60,5 L56,4 Q79,16 76,48 V57Z");
                P("485389","M-88,46 L-75,18 -42,13 -8,45 22,13 56,9 74,42 55,42 39,26 15,57 H-49L-66,31 -72,49Z");
                P(accent,"M-49,26 L-28,40 0,20 31,16 2,54 -23,58Z");
                L("15213A",16,"M-95,-38 Q-91,-118 -15,-119 Q64,-120 80,-38");
                L(accent,3,"M-95,-42 Q-86,-125 -12,-125 Q61,-125 80,-45");
                R("303F69",66,-65,25,49,10);
                R(accent,79,-58,9,34,4);
                P(fur,"M-92,-30 Q-93,-45 -82,-63 L-90,-124 Q-90,-130 -84,-127 L-36,-99 Q-10,-106 23,-99 L67,-128 Q73,-131 73,-124 L70,-64 Q80,-46 76,-29 L87,-34 79,-17 92,-16 Q82,0 60,14 Q-18,43 -68,10 Q-90,1 -103,-16 L-94,-16 -106,-34Z");
                P(shade,"M-84,-119 L-45,-96 Q-59,-92 -77,-72 Z M64,-119 L63,-75 Q52,-90 32,-96Z M-46,-88 Q-25,-100 11,-97 L-6,-94 -2,-89 -23,-91 -19,-85Z");
                P(buddy?"FF938A":"F08D70","M-83,-116 L-57,-96 Q-72,-90 -76,-83Z M63,-115 L60,-85 43,-96Z");
                P(buddy?"BD4F36":"4E4656","M-76,-82 L-80,-94 -73,-90 -74,-101 -65,-95 -56,-99Z M43,-96 L55,-102 53,-96 60,-100 61,-85 Z");
                if (buddy) {
                    P(shade,"M-31,-98 L-20,-74 -20,-100Z M-12,-100 L-5,-78 1,-100 Z M7,-99 L10,-82 18,-99Z");
                    P("FFF1C8","M-52,-6 Q-24,-6 -9,-36 Q11,-7 46,-7 Q4,32 -52,-6Z");
                    P(shade,"M-86,-30 L-61,-25 -86,-20Z M64,-37 L48,-27 72,-25Z");
                }
                for(int i=0;i<2;i++)
                {
                    At(i==0?-34:32,-46,1);
                    if (buddy && i==0)
                        P("202037","M-21,5 Q-6,-27 21,-2 L12,-1 22,6 Q-3,-5 -21,10Z");
                    else
                    {
                        O(eye,0,0,23,24);
                        O("090D18",8,-1,buddy?10:7,17);
                        O("FAFFE8",4,-10,3.1,3.1);
                    }
                    End();
                }
                P(buddy?"65353A":"FCA385","M-7,-29 Q-1,-32 5,-29 L-1,-23Z");
                L(buddy?"65353A":"CEB4AE",1.8,"M-1,-24 Q-5,-18 -11,-21 M-1,-24 Q3,-18 10,-21");
                L(buddy?"7C3833":"FFF2C9",2,"M-64,-26 L-101,-34 M-63,-20 L-106,-19 M-61,-15 L-91,-8 M58,-24 L100,-33 M59,-18 L105,-18 M58,-13 L97,-5");
                R("151A38",-110,-70,40,63,13);
                R("48547E",-113,-67,33,57,11);
                R("293359",-114,-61,25,47,9);
                P(accent,"M-111,-48 L-96,-56 V-47 L-111,-39 Z M-111,-35 L-96,-43 V-34 L-111,-26 Z");
                L("1D2034",6,"M-93,-19 Q-89,13 -31,0");
                L("68779E",2,"M-93,-19 Q-89,13 -35,0");
                R("3E4967",-40,-8,27,14,6); R(accent,-24,-4,7,5,2);
                End();
            }
            void Bot(double x,double y,double s,double tilt,string shell,string shade,string led,int face)
            {
                At(x,y,s,tilt);
                // Hover pads and articulated torso.
                O("65FFCA6C",1,64,21,7); O("EFFFFA",1,64,14,3);
                R("332843",-19,48,40,14,6);
                R("24253A",-32,14,65,41,15);
                R(shade,-37,26,74,29,13);
                R(shell,-36,22,62,28,10);
                R("42384D",-21,34,23,10,5); R(led,-17,37,15,4,2);
                for(int j=-1;j<=1;j+=2) {
                    At(j*40,23,1,j*-20);
                    R("272238",-11,6,24,26,10);
                    R(shade,-12,1,24,23,7); R(shell,-11,0,19,18,6);
                    R("524564",-8,26,18,10,4);
                    End();
                }
                L("332843",5,"M8,-26 L17,-50 H30");
                O("35243D",30,-50,10,10); O(led,30,-50,6.6,6.6);
                R("392440",-56,-15,114,28,12);
                R("30233D",-52,-33,105,66,22);
                R(shade,-50,-36,101,65,20); R(shell,-50,-36,91,58,19);
                R("FFF7C2",-33,-33,46,4,2);
                R("5E3F58",-49,-24,84,46,16);
                R("201B35",-50,-25,82,43,15);
                P("433956","M-41,-22 H-19 L-41,13 Q-48,9 -47,-2 L-46,-15Z M-11,-22 H-4 L-28,14 H-34Z");
                R("4B3552",34,-18,23,35,9); R(shade,38,-16,19,28,7);
                R("422C47",44,-11,7,17,3);
                if(face==0) {
                    R(led,-32,-12,10,18,5); R(led,-6,-12,10,18,5);
                    P(led,"M-21,5 Q-14,10 -8,5 Q-15,15 -21,5Z");
                }
                else if(face==1) L(led,5.5,"M-35,2 L-27,-6 -21,2 M-7,2 L0,-6 6,2");
                else L(led,6,"M-34,-10 L-22,-1 -34,6 M3,-10 L-9,-1 3,6");
                End();
            }
            public void Compose()
            {
                Hangar();
                Cat(82,144,.625,-7,true);
                Cat(220,139,.864,5,false);
                P("161B38","M0,151 L165,165 304,154 281,190 H0Z");
                P("414D7B","M0,154 L166,168 295,157 283,177 165,184 0,169Z");
                L("6DF2F6",3,"M0,153 L165,167 299,155");
                P("19233C","M19,154 H62 L69,177 H27Z M230,159 H283 L269,177 H224Z");
                P("E7FF4C","M243,163 L250,162 243,174 236,175Z M255,162 L262,161 255,173 248,174Z M267,161 L274,160 267,172 260,173Z");
                O("50201938",441,174,66,7); O("B7FFBC73",441,172,33,1.4);
                Bot(539,53,.55,-10,"FFD8A1","E98549","85FFFE",1);
                Bot(591,103,.56,10,"F2EFFF","A985E5","FF8BA2",2);
                Bot(443,94,1.05,-6,"FFBD47","DF582F","FBFD82",0);
                P("FFF58E","M362,77 L380,66 382,71 364,80Z M366,87 L380,84 V89 L366,90Z");
            }
        }
    }
}
