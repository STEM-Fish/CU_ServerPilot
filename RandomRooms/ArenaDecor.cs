using System;
using System.Collections.Generic;

namespace CU_RandomRooms
{
    // v0.6 detailed procedural pixel-art dressing. Every size class has three themes.
    // Hard metal/stone is always above the 8-tile walking lane; only breakable wood, leaves,
    // soil or explicitly interactive original prefabs can touch it.
    public static class ArenaDecor
    {
        const ushort Air=ArenaGenerator.Air, Steel=ArenaGenerator.Steel, Alloy=ArenaGenerator.Alloy;
        const ushort Glass=ArenaGenerator.Glass, Rubber=ArenaGenerator.Rubber, Wood=ArenaGenerator.Wood;
        const ushort Marble=ArenaGenerator.Marble, Brick=ArenaGenerator.Brick, Scaffold=ArenaGenerator.Scaffold;
        const ushort Soil=ArenaGenerator.Soil, Log=ArenaGenerator.Log, Leaves=ArenaGenerator.Leaves;
        const ushort Grass=ArenaGenerator.Grass, Copper=ArenaGenerator.Copper, Concrete=ArenaGenerator.Concrete;
        const int S=ArenaPlan.Size; const float WX=512f;

        static bool InRoom(RoomInfo r,int x,int y){return x>=r.IX0&&x<r.IX1&&y>=r.Floor&&y<r.IY1;}
        static int At(int x,int y){return x*S+y;}
        public static bool IsBreakable(ushort b){return b==Wood||b==Log||b==Leaves||b==Grass||b==Glass||b==Rubber||b==Soil;}

        static bool Put(ArenaPlan p,RoomInfo rm,bool[] res,int x,int y,ushort b)
        {
            if(!InRoom(rm,x,y))return false; if(!IsBreakable(b)&&y<rm.Floor+8)return false;
            int i=At(x,y); if(p.Blocks[i]!=Air||res[i])return false;
            p.Blocks[i]=b; p.DecorCells++; return true;
        }
        static ushort Ch(char c){
            switch(c){case 'S':return Steel;case 'A':return Alloy;case 'G':return Glass;case 'R':return Rubber;
                case 'W':return Wood;case 'L':return Log;case 'M':return Marble;case 'B':return Brick;
                case 'K':return Scaffold;case 'C':return Copper;case 'O':return Soil;case 'V':return Leaves;
                case 'g':return Grass;case 'T':return Concrete;default:return Air;}
        }
        static bool Stamp(ArenaPlan p,RoomInfo rm,bool[] res,int x,int y,string[] art)
        {
            int h=art.Length,w=art[0].Length;
            for(int j=0;j<h;j++)if(art[j].Length!=w)return false;
            for(int j=0;j<h;j++)for(int i=0;i<w;i++){
                char c=art[j][i];if(c=='.'||c==' ')continue;ushort b=Ch(c);if(b==Air)return false;
                int xx=x+i,yy=y+j;if(!InRoom(rm,xx,yy))return false;if(!IsBreakable(b)&&yy<rm.Floor+8)return false;
                int k=At(xx,yy);if(p.Blocks[k]!=Air||res[k])return false;
            }
            for(int j=0;j<h;j++)for(int i=0;i<w;i++){char c=art[j][i];if(c=='.'||c==' ')continue;int k=At(x+i,y+j);p.Blocks[k]=Ch(c);p.DecorCells++;}
            return true;
        }
        static bool Top(ArenaPlan p,RoomInfo rm,bool[] res,Rng rng,string[] art)
        {
            int w=art[0].Length,h=art.Length;if(w>rm.Width||h>rm.Height-8)return false;int span=rm.Width-w+1;
            for(int t=0;t<Math.Min(24,span);t++){int x=rm.IX0+(rng.Next(span)+t)%span;if(Stamp(p,rm,res,x,rm.IY1-h,art))return true;}return false;
        }
        static bool Ground(ArenaPlan p,RoomInfo rm,bool[] res,Rng rng,string[] art)
        {
            int w=art[0].Length,h=art.Length;if(w>rm.Width||h>rm.Height)return false;int span=rm.Width-w+1;
            for(int t=0;t<Math.Min(24,span);t++){int x=rm.IX0+(rng.Next(span)+t)%span;if(Stamp(p,rm,res,x,rm.Floor,art))return true;}return false;
        }
        static void Frame(ArenaPlan p,RoomInfo rm,bool[] res,int x,int y,int w,int h,ushort b){
            for(int i=0;i<w;i++){Put(p,rm,res,x+i,y,b);Put(p,rm,res,x+i,y+h-1,b);} for(int j=1;j<h-1;j++){Put(p,rm,res,x,y+j,b);Put(p,rm,res,x+w-1,y+j,b);}
        }
        static void AddEntity(ArenaPlan p,RoomInfo rm,string prefab,float tx,float surfOff,float rot=0f,bool flip=false,string tag="entity"){
            p.Loot.Add(new LootInfo{Prefab=prefab,X=tx-WX,Y=rm.Floor-WX+surfOff,Rotation=rot,FlipX=flip,BlockX=(int)Math.Floor(tx),BlockY=rm.Floor-1,Tag=tag});
        }
        static bool BoxSpot(ArenaPlan p,RoomInfo rm,bool[] res,int x,int w,int h){
            if(x<rm.IX0||x+w>rm.IX1)return false;
            for(int dx=0;dx<w;dx++)for(int dy=0;dy<h;dy++)if(p.Get(x+dx,rm.Floor+dy)!=Air||res[At(x+dx,rm.Floor+dy)])return false;return true;
        }
        static bool BoxAt(ArenaPlan p,RoomInfo rm,bool[] res,Rng rng,string prefab,int w,int h,float surfOff,float rot=0f){
            int span=rm.Width-w;if(span<0)return false;
            for(int t=0;t<Math.Min(20,span+1);t++){int x=rm.IX0+(rng.Next(span+1)+t)%(span+1);
                if(BoxSpot(p,rm,res,x,w,h)){AddEntity(p,rm,prefab,x+w*0.5f,surfOff,rot,rng.Chance(50),prefab);return true;}}
            return false;
        }
        static void Trunk(ArenaPlan p,RoomInfo rm,bool[] res,int tx,int y0,int th,int tw,Rng rng){
            for(int j=0;j<th;j++){int w=tw+(j<5?2:0)-(j>th*3/4?1:0);for(int i=-w/2;i<=w/2;i++)Put(p,rm,res,tx+i,y0+j,((i+j*2)%5==0?Log:Wood));}
        }
        static void Crown(ArenaPlan p,RoomInfo rm,bool[] res,int tx,int cy,int rx,int ry,Rng rng){
            for(int j=-ry;j<=ry;j++)for(int i=-rx;i<=rx;i++){double q=i/(double)rx*i/(double)rx+j/(double)ry*j/(double)ry;if(q<=1.0){
                ushort b=((i*7+j*3+1000)%17==0)?Grass:(((i*3+j*5+1000)%19==0)?Wood:Leaves);Put(p,rm,res,tx+i,cy+j,b);}}
        }
        static bool FloorAir(ArenaPlan p,RoomInfo rm,int x,int h){if(x<rm.IX0||x>=rm.IX1)return false;for(int j=0;j<h;j++)if(p.Get(x,rm.Floor+j)!=Air)return false;return true;}
        static void AddLadder(ArenaPlan p,RoomInfo rm,bool[] res,int lx){
            // Cut a 3-wide trellis slot through the beds/trees and put an interoperable original ladder in it.
            for(int x=lx-1;x<=lx+1;x++)if(x>rm.IX0&&x<rm.IX1-1)for(int y=rm.Floor;y<rm.IY1;y++){int k=At(x,y);if(p.Blocks[k]!=Air){p.Blocks[k]=Air;p.DecorCells--;}}
            p.Loot.Add(new LootInfo{Prefab="ladder",X=lx+0.5f-WX,Y=rm.Floor-WX+1.5f,Span=rm.IY1-rm.Floor-1,BlockX=lx,BlockY=rm.Floor-1,Tag="ladder"});
        }

        // v0.7+: leave every grid room empty (no themes, prefab decor, boxes or ladders).
        // v0.21: only corridor links get automatic lamps; room lights are authored by hand.
        internal static void ApplyLightingOnly(ArenaPlan p,Rng rng)
        {
            p.DecorCells=0; p.Loot.Clear();
            foreach(RoomInfo rm in p.Rooms) rm.Theme="";
            AddLighting(p,rng);
        }

        internal static void Apply(ArenaPlan p,Rng rng)
        {
            p.DecorCells=0;p.Loot.Clear();bool[] res=new bool[S*S];
            foreach(RopeInfo r in p.Ropes){RoomInfo ur=p.Rooms[r.UpperRoom];int yEnd=Math.Min(S,Math.Min(r.YMax+12,ur.IY1));
                for(int x=r.XMin-1;x<=r.XMin+r.Width;x++)for(int y=r.YMin;y<yEnd;y++)if(x>=0&&x<S)res[At(x,y)]=true;}
            foreach(VentInfo v in p.Vents){RoomInfo tr=p.Rooms[v.TargetRoom];for(int x=v.XMin-2;x<=v.XMax+2;x++)for(int y=tr.Floor;y<tr.IY1;y++)if(x>=0&&x<S)res[At(x,y)]=true;}
            foreach(LinkInfo li in p.Links){if(li.Kind==EdgeKind.Rope)continue;int top=Math.Min(li.Y+li.Height+2,li.Y+10);
                for(int x=li.XMin-3;x<=li.XMax+3;x++)for(int y=li.Y;y<=top;y++)if(x>=0&&x<S&&y>=0&&y<S)res[At(x,y)]=true;}

            string[][] themes={
                new[]{"crate_depot","tool_wall","coolant_tanks"},
                new[]{"server_racks","med_bay","hydro_lab"},
                new[]{"server_hall","workshop","greenhouse"},
                new[]{"fusion_reactor","botanical_atrium","smelter"},
                new[]{"grand_biodome","arc_reactor","archive_vault"}};
            string[] tiers={"Small","Normal","Large","XL","XXL"};int grid=p.Rooms.Count-3;
            for(int t=0;t<5;t++){List<RoomInfo> list=new List<RoomInfo>();for(int i=0;i<grid;i++)if(p.Rooms[i].Tier==tiers[t])list.Add(p.Rooms[i]);
                rng.Shuffle(list);for(int i=0;i<list.Count;i++){RoomInfo rm=list[i];string th=themes[t][i%3];rm.Theme=th;BuildTheme(p,rm,th,rng,res);}}
            AddLighting(p,rng);
        }

        static void BuildTheme(ArenaPlan p,RoomInfo rm,string th,Rng rng,bool[] res)
        {
            if(th=="crate_depot")BuildCrateDepot(p,rm,rng,res);
            else if(th=="tool_wall")BuildToolWall(p,rm,rng,res);
            else if(th=="coolant_tanks")BuildCoolant(p,rm,rng,res);
            else if(th=="server_racks")BuildServerRacks(p,rm,rng,res,false);
            else if(th=="server_hall")BuildServerRacks(p,rm,rng,res,true);
            else if(th=="med_bay")BuildMedBay(p,rm,rng,res);
            else if(th=="hydro_lab")BuildHydro(p,rm,rng,res,false);
            else if(th=="greenhouse")BuildHydro(p,rm,rng,res,true);
            else if(th=="workshop")BuildWorkshop(p,rm,rng,res);
            else if(th=="fusion_reactor")BuildFusion(p,rm,rng,res,false);
            else if(th=="arc_reactor")BuildFusion(p,rm,rng,res,true);
            else if(th=="botanical_atrium")BuildBiodome(p,rm,rng,res,false);
            else if(th=="grand_biodome")BuildBiodome(p,rm,rng,res,true);
            else if(th=="smelter")BuildSmelter(p,rm,rng,res);
            else if(th=="archive_vault")BuildArchive(p,rm,rng,res);
        }

        // ---------- Small: 24 x 20 interior ----------
        static void BuildCrateDepot(ArenaPlan p,RoomInfo rm,Rng rng,bool[] res)
        {
            string[] shelves={"SSSSSSASSSSSSASSSSSS","SAAAAASAAAAASAAAAAS","SWWWWWSWBWBWWSWWWWWS","SWLWWWSWWWWWWSWLWWWS","SWWWWWSBWBBWWSWWWWWS","SAAAAASAAAAASAAAAAS","SWWWWWSWWLWWWSWWWWWS","SSSSSSSSSSSSSSSSSSSS"};
            Top(p,rm,res,rng,shelves);
            string[] names={"containercrate","medcrate","lifepodchest"};int n=0;for(int i=0;i<3;i++){if(BoxAt(p,rm,res,rng,names[(i+rng.Next(3))%3],i==2?3:4,i==2?3:4,i==2?1.05f:3f,rng.Range(-6,7)))n++;}
            if(n==0)BoxAt(p,rm,res,rng,"containercrate",4,4,3f,0f);
            if(rng.Chance(50))AddEntity(p,rm,"lifepodlight",rm.IX0+rm.Width/2+0.5f,13f,0f,false,"lamp");
        }
        static void BuildToolWall(ArenaPlan p,RoomInfo rm,Rng rng,bool[] res)
        {
            string[] peg={"SSSSSSSSSSSSSSSSSSSSSS","SAAAAAAAAAAAAAAAAAAAAS","SA..CC....AA.....MM..S","SA..CC....AA.....MM..S","SA.CCCCC..AA...MM....S","SA..CC....AA..MMM....S","SA..CC....AA...MM....S","SAAAAAAAAAAAAAAAAAAAAS","SRRRRRRRRRRRRRRRRRRRRS"};
            Top(p,rm,res,rng,peg);
            BoxAt(p,rm,res,rng,"containercrate",5,5,3f,0f);BoxAt(p,rm,res,rng,"medcrate",4,4,3f,0f);
            string[] tool={"..AA...","..AA...","AAAAAA.","..AA...","..AA..."};Top(p,rm,res,rng,tool);
        }
        static void BuildCoolant(ArenaPlan p,RoomInfo rm,Rng rng,bool[] res)
        {
            string[] tank={".AAA.","AGEGA","AGGGG","AGGGG","AGGGG","AGGGG","AGGGG","AGGGG","AAAAA"};
            for(int k=0;k<3;k++)if(Stamp(p,rm,res,rm.IX0+2+k*7,rm.Floor+9,tank)){Put(p,rm,res,rm.IX0+4+k*7,rm.Floor+13,Glass);}
            string[] pipes={"ACCCCCCCCCCCCCCCCCCCCCA","ACCCCCCCCCCCCCCCCCCCCCA"};Top(p,rm,res,rng,pipes);
            if(rng.Chance(60))AddEntity(p,rm,"glowplant",rm.IX0+5.5f,1.25f,rng.Range(-7,8),rng.Chance(50),"glowplant");
            BoxAt(p,rm,res,rng,"medcrate",4,4,3f,0f);
        }

        // ---------- Normal: 40 x 32 interior ----------
        static void BuildServerRacks(ArenaPlan p,RoomInfo rm,Rng rng,bool[] res,bool hall)
        {
            int top=rm.IY1;int levels=hall?3:2;int lh=8;int gap=hall?3:4;int rw=7;int n=hall?6:4;int total=n*rw+(n-1)*2;int sx=rm.IX0+(rm.Width-total)/2;
            for(int lv=0;lv<levels;lv++){int y=top-(lv+1)*(lh+gap);
                for(int i=0;i<n;i++){int x=sx+i*(rw+2);
                    for(int dy=0;dy<lh;dy++)for(int dx=0;dx<rw;dx++){
                        ushort b=Steel;if(dx!=0&&dx!=rw-1&&dy!=0&&dy!=lh-1){if(dy==3||dy==5||dy==7)b=Alloy;else if(dx==2||dx==4)b=((i+dy*3+lv)%5==0?Glass:Rubber);else b=Rubber;if(dy==lh-2&&dx>=2&&dx<=rw-3)b=Alloy;}
                        Put(p,rm,res,x+dx,y+dy,b);}
                    Put(p,rm,res,x+1,y+lh-2,Copper);Put(p,rm,res,x+rw-2,y+lh-2,Glass);
                }
                for(int x=sx;x<sx+total;x++)if((x-sx)%10<7)Put(p,rm,res,x,y+lh-1,Alloy);
            }
            Top(p,rm,res,rng,new[]{"SAS","AGA","SAS"});
            BoxAt(p,rm,res,rng,"containercrate",5,5,3f,0f);
            if(hall){BoxAt(p,rm,res,rng,"dropcapsule",5,9,0f,rng.Range(0,360));Top(p,rm,res,rng,new[]{"SASASAS","AGAGAGA"});}
        }
        static void BuildMedBay(ArenaPlan p,RoomInfo rm,Rng rng,bool[] res)
        {
            int cx=rm.IX0+rm.Width/2,top=rm.IY1;
            string[] lamp={"..AAAA..",".AGGGGA.","AGGGGGGA","AGGGGGGA","AGGGGGGA","AGGGGGGA",".AGGGGA.","..AAAA.."};
            Stamp(p,rm,res,cx-4,top-12,lamp);
            Stamp(p,rm,res,rm.IX0+3,top-12,new[]{".GGGGGG.","GGGGGGGG","GGGGGGGG",".GGGGGG."});
            for(int k=0;k<2;k++){string[] cot={"AAAAAAA","MGGGGGM","MMMMMMM","AMMMMA","A....A"};Stamp(p,rm,res,rm.IX0+10+k*13,rm.Floor+8,cot);}
            Stamp(p,rm,res,rm.IX0+26,top-9,new[]{".CCC.","CGGGC","CGGGC","CGGGC","CGGGC","CGGGC","CCCCC"});
            BoxAt(p,rm,res,rng,"medcrate",4,4,3f,0f);BoxAt(p,rm,res,rng,"medcrate",4,4,3f,0f);BoxAt(p,rm,res,rng,"lifepodchest",3,3,1.05f,0f);
            if(FloorAir(p,rm,rm.IX0+8,4))AddEntity(p,rm,"glowplant",rm.IX0+8.5f,1.25f,rng.Range(-5,6),false,"glowplant");
        }
        static void BuildHydro(ArenaPlan p,RoomInfo rm,Rng rng,bool[] res,bool big)
        {
            int top=rm.IY1;int rows=big?3:2;
            for(int r=0;r<rows;r++){int y=rm.Floor+9+r*(big?10:11);int w=rm.Width-6;
                for(int i=0;i<w;i++){Put(p,rm,res,rm.IX0+3+i,y,Alloy);Put(p,rm,res,rm.IX0+3+i,y+1,Soil);Put(p,rm,res,rm.IX0+3+i,y+2,Soil);if(i%3==0)Put(p,rm,res,rm.IX0+3+i,y+3,Grass);}
                for(int x=rm.IX0+7;x<rm.IX0+2+w;x+=rng.Range(4,8)){int ph=rng.Range(2,6);for(int j=0;j<ph;j++)Put(p,rm,res,x,y+3+j,j==ph-1?Leaves:Grass);}
            }
            if(FloorAir(p,rm,rm.IX0+5,5))AddEntity(p,rm,"glowplant",rm.IX0+5.5f,1.25f,0f,true,"glowplant");
            if(big){if(FloorAir(p,rm,rm.IX1-9,6))AddEntity(p,rm,"hydreed",rm.IX1-8.5f,2.6f,0f,true,"hydreed");if(FloorAir(p,rm,rm.IX0+rm.Width/2,8))AddEntity(p,rm,"geotree",rm.IX0+rm.Width/2+0.5f,3f,0f,false,"geotree");}
            BoxAt(p,rm,res,rng,"containercrate",5,5,3f,0f);BoxAt(p,rm,res,rng,"medcrate",4,4,3f,0f);
        }

        // ---------- Large: 60 x 48 interior ----------
        static void BuildWorkshop(ArenaPlan p,RoomInfo rm,Rng rng,bool[] res)
        {
            int top=rm.IY1,mid=rm.IX0+rm.Width/2;
            for(int x=rm.IX0+3;x<rm.IX1-3;x++){Put(p,rm,res,x,top-3,Scaffold);if((x-rm.IX0)%3==0)Put(p,rm,res,x,top-2,Steel);if((x-rm.IX0)%3==1)Put(p,rm,res,x,top-4,Steel);}
            for(int x=mid-6;x<=mid+6;x++){Put(p,rm,res,x,top-3,Alloy);Put(p,rm,res,x,top-4,Alloy);}
            for(int y=top-15;y<top-4;y++)Put(p,rm,res,mid,y,Copper);
            Stamp(p,rm,res,mid-2,top-14,new[]{"CC.CC",".CCC.","..C..","..C..","..C..",".CCC.","C...C"});
            int bx=rm.IX0+5,by=rm.Floor+8;
            for(int j=0;j<8;j++)for(int i=0;i<16;i++)Put(p,rm,res,bx+i,by+j,Steel);
            for(int i=1;i<15;i+=3)Put(p,rm,res,bx+i,by+3,Copper);
            for(int i=2;i<15;i+=4){Put(p,rm,res,bx+i,by+2,Glass);Put(p,rm,res,bx+i,by+5,Rubber);}
            for(int i=0;i<24;i++){Put(p,rm,res,rm.IX0+32+i,rm.Floor+8,Alloy);Put(p,rm,res,rm.IX0+32+i,rm.Floor+9,i%3==0?Copper:Steel);}
            BoxAt(p,rm,res,rng,"containercrate",5,5,3f,0f);BoxAt(p,rm,res,rng,"medcrate",4,4,3f,0f);BoxAt(p,rm,res,rng,"lifepodchest",3,3,1.05f,0f);
        }
        static void BuildSmelter(ArenaPlan p,RoomInfo rm,Rng rng,bool[] res)
        {
            int top=rm.IY1,mid=rm.IX0+rm.Width/2;
            for(int j=0;j<26;j++)for(int i=0;i<30;i++){int x=mid-15+i,y=rm.Floor+8+j;if(y>=top)continue;ushort b=((j==0||j==25||i==0||i==29)?Steel:((j==5||j==19)?Copper:Brick));
                if(i>=5&&i<=24&&j>=3&&j<=22){b=Brick;if(i>=8&&i<=21&&j>=8&&j<=18){double dx=i-14.5,dy=j-13;double d=Math.Sqrt(dx*dx+dy*dy);if(d<4.5)b=Glass;else if(d<6.2)b=(dy<0?Alloy:Copper);else b=Rubber;}}
                Put(p,rm,res,x,y,b);}
            for(int j=0;j<8;j++)for(int i=0;i<9;i++)Put(p,rm,res,mid-4+i,rm.Floor+34+j,(j==0||i==0||i==8)?Steel:Alloy);
            for(int i=0;i<5;i++)Put(p,rm,res,mid-2+i,top-3,Glass);
            for(int k=-1;k<=1;k+=2){string[] cru={".AAAAA.","AACCAA","ACCCCA","ACCCCA","CCCCCC"};Stamp(p,rm,res,mid+k*20-3,rm.Floor+11,cru);}
            BoxAt(p,rm,res,rng,"containercrate",5,5,3f,0f);BoxAt(p,rm,res,rng,"medcrate",4,4,3f,0f);
        }

        // ---------- XL: 88 x 64 interior ----------
        static void BuildFusion(ArenaPlan p,RoomInfo rm,Rng rng,bool[] res,bool big)
        {
            int top=rm.IY1,mid=rm.IX0+rm.Width/2,rx=big?30:25,ry=big?18:16;int cy=rm.Floor+8+(top-rm.Floor-8)/2+2;
            for(int j=-ry-5;j<=ry+5;j++)for(int i=-rx-5;i<=rx+5;i++){double dx=i/(double)rx,dy=j/(double)ry,q=dx*dx+dy*dy;
                if(q<=1.0&&q>=0.78){ushort b=(Math.Abs(dx)<0.09||Math.Abs(dy)<0.09)?Alloy:Copper;if(Math.Abs(dx)>0.7&&Math.Abs(dy)>0.7)b=Steel;Put(p,rm,res,mid+i,cy+j,b);}
                else if(q<0.78&&q>=0.45){if((i+j*2)%11==0||(j+ry)%6==0)Put(p,rm,res,mid+i,cy+j,Glass);}
                else if(q<0.45&&q>=0.10){if((i*i+j*j)%3==0)Put(p,rm,res,mid+i,cy+j,Alloy);if(q<0.19)Put(p,rm,res,mid+i,cy+j,Glass);}
                else if(q<0.04)Put(p,rm,res,mid+i,cy+j,Marble);}
            for(int x=mid-rx;x<=mid+rx;x++){Put(p,rm,res,x,cy+ry+5,Copper);Put(p,rm,res,x,cy+ry+6,Steel);}
            for(int side=-1;side<=1;side+=2){int px=mid+side*(rx+8);for(int y=rm.Floor+8;y<top;y++)for(int dx=-1;dx<=1;dx++){ushort b=(Math.Abs(dx)==1?Steel:Alloy);if((y-rm.Floor)%7<2)b=Glass;Put(p,rm,res,px+dx,y,b);}for(int y=cy;y<top;y+=4)Put(p,rm,res,px,y,Copper);}
            for(int i=-rx/2;i<=rx/2;i+=3)for(int s=-1;s<=1;s+=2)Put(p,rm,res,mid+i,top-1-(Math.Abs(i)%7)-s,Copper);
            AddEntity(p,rm,"emissivecrystal",mid+0.5f,20f,0f,false,"crystal_core");BoxAt(p,rm,res,rng,"containercrate",5,5,3f,0f);BoxAt(p,rm,res,rng,"medcrate",4,4,3f,0f);
        }
        static void BuildBiodome(ArenaPlan p,RoomInfo rm,Rng rng,bool[] res,bool big)
        {
            int top=rm.IY1,mid=rm.IX0+rm.Width/2,F=rm.Floor;int tiers=big?4:3;int gap=big?15:16;int tierBase=F+9;int span=rm.Width-10;
            for(int lv=0;lv<tiers;lv++){int y=tierBase+lv*gap;if(y+3>=top)break;int lean=lv%2==0?0:4;int w=span-lean*2;
                for(int i=0;i<w;i++){Put(p,rm,res,rm.IX0+5+lean+i,y+1,Soil);Put(p,rm,res,rm.IX0+5+lean+i,y+2,Soil);if(i%2==0)Put(p,rm,res,rm.IX0+5+lean+i,y+3,Grass);Put(p,rm,res,rm.IX0+5+lean+i,y,Alloy);Put(p,rm,res,rm.IX0+5+lean+i,y-1,Steel);}
                if(FloorAir(p,rm,rm.IX0+8+lean,4))AddEntity(p,rm,"glowplant",rm.IX0+8.5f+lean,(y+3)-F+1.25f,0f,lv%2==0,"glowplant");
            }
            int th=big?30:26;int baseY=F+8;Trunk(p,rm,res,mid,baseY,th,big?6:5,rng);Crown(p,rm,res,mid,baseY+th-3,big?21:17,big?11:9,rng);
            // two secondary trees on upper beds, different height and spread
            int sx1=rm.IX0+18,by1=tierBase+gap+3;Trunk(p,rm,res,sx1,by1,big?13:10,3,rng);Crown(p,rm,res,sx1,by1+(big?14:11),big?10:8,big?7:6,rng);
            int sx2=rm.IX1-19,by2=tierBase+2*gap+3;Trunk(p,rm,res,sx2,by2,big?10:8,3,rng);Crown(p,rm,res,sx2,by2+(big?11:9),big?9:7,big?6:5,rng);
            if(big){if(FloorAir(p,rm,rm.IX0+9,5))AddEntity(p,rm,"geotree",rm.IX0+9.5f,3f,0f,true,"geotree");if(FloorAir(p,rm,rm.IX1-10,5))AddEntity(p,rm,"hydreed",rm.IX1-9.5f,2.6f,0f,false,"hydreed");AddEntity(p,rm,"mushlight",rm.IX0+rm.Width/2+0.5f,4f,0f,false,"mushlight");}
            AddLadder(p,rm,res,rm.IX0+12);
            BoxAt(p,rm,res,rng,"containercrate",5,5,3f,0f);BoxAt(p,rm,res,rng,"medcrate",4,4,3f,0f);
        }
        static void BuildArchive(ArenaPlan p,RoomInfo rm,Rng rng,bool[] res)
        {
            int top=rm.IY1,F=rm.Floor,mid=rm.IX0+rm.Width/2;
            for(int side=0;side<2;side++){int bx=side==0?rm.IX0+4:rm.IX1-22;int bw=18;
                for(int y=F+10;y<top-2;y++){for(int i=0;i<bw;i++){ushort b=Steel;if(i==0||i==bw-1)b=Alloy;else if((y-F)%5==0||(y-F)%5==4)b=Alloy;else if(i%3==0)b=Glass;else b=((i*7+y)%11==0?Copper:Rubber);Put(p,rm,res,bx+i,y,b);}}
                for(int y=F+13;y<top-4;y+=9)for(int i=1;i<bw-1;i++)if(i%2==1)Put(p,rm,res,bx+i,y,Brick);
            }
            for(int j=-12;j<=12;j++)for(int i=-12;i<=12;i++){int d=Math.Abs(i)+Math.Abs(j);if(d==12)Put(p,rm,res,mid+i,F+34+j,Marble);else if(d==11)Put(p,rm,res,mid+i,F+34+j,Glass);else if(d==10)Put(p,rm,res,mid+i,F+34+j,Copper);else if(d<=6&&((i==0)||(j==0)))Put(p,rm,res,mid+i,F+34+j,(i+j)%2==0?Glass:Alloy);else if(i*i+j*j<10)Put(p,rm,res,mid+i,F+34+j,Glass);}
            BoxAt(p,rm,res,rng,"containercrate",5,5,3f,0f);BoxAt(p,rm,res,rng,"lifepodchest",3,3,1.05f,0f);BoxAt(p,rm,res,rng,"medcrate",4,4,3f,0f);
        }

        static bool LampSpotFree(ArenaPlan p,int x,int y){
            if(p.Blocks[At(x,y)]!=Air)return false;
            foreach(LootInfo e in p.Loot)if(e.Prefab=="lifepodlight"&&Math.Abs(e.X+WX-(x+0.5f))<0.7f&&Math.Abs(e.Y+WX-(y+0.5f))<0.8f)return false;
            return true;
        }
        static void AddLighting(ArenaPlan p,Rng rng)
        {
            // v0.21: room lights are authored by hand in the building map. Automatic
            // lighting is only for walk-through links, so no per-room lamp pass here.

            foreach(LinkInfo li in p.Links){if(li.Kind==EdgeKind.Rope)continue;int len=li.XMax-li.XMin+1;int count=Math.Max(1,len/32);
                for(int k=0;k<count;k++){int x=li.XMin+(int)((k+0.5f)*len/count);int ty=li.Height>=8?li.Y+li.Height-2:li.Y+(int)((li.Height-1)*0.5f);
                    if(p.Blocks[At(x,ty)]!=Air){for(int off=1;off<len;off++){int tx=li.XMin+(x-li.XMin+off)%len;if(p.Blocks[At(tx,ty)]==Air){x=tx;break;}}}
                    float y=ty-WX+.5f;
                    p.Loot.Add(new LootInfo{Prefab="lifepodlight",X=x+0.5f-WX,Y=y,Rotation=0f,FlipX=false,BlockX=x,BlockY=li.Y-1,Tag="corridor_lamp"});}}
        }
    }
}
