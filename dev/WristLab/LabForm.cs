using System;
using System.IO;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Diagnostics;
using System.Collections.Generic;
using System.Windows.Forms;

namespace WristLab;

internal sealed class LabForm : Form
{
    const int W=1160,H=832;
    const int Paper=0x14141b, Surface=0x202129, Tile=0x30313e, TextColor=0xf4f1fb,
        Muted=0xbebed0, Purple=0xd0bcff, OnPurple=0x321865, Mint=0x96edcc, Dark=0x0b0b13;
    readonly WatchRuntime watch;
    readonly Timer timer=new Timer { Interval=15 };
    Bitmap grid;
    bool gridBright;
    long nextControls;
    (string Page,bool Compact,bool Intro,bool Playing,string Song,string Source,int Count,string Status,bool Lyrics) controls;
    readonly Dictionary<(int,bool,bool),Font> fonts=new();
    readonly List<(string Id,RectangleF Box,string Tip,bool Active)> buttons=new();
    readonly ToolTip tips=new ToolTip { InitialDelay=550,ReshowDelay=200,AutoPopDelay=4500 };
    readonly StringFormat near=new StringFormat(StringFormat.GenericTypographic) {
        LineAlignment=StringAlignment.Center,Trimming=StringTrimming.EllipsisCharacter,FormatFlags=StringFormatFlags.NoWrap };
    readonly StringFormat center;
    readonly StringFormat right;
    RectangleF texture;
    string hot="",down="",focus="",message="",native="";
    bool dragging,frozen,bright;
    long messageUntil,lastSample;
    double avg;
    int frames,draws;
    PointF mouse;
    public string Next {get;private set;}
    internal RectangleF ImageBounds=>texture;
    public LabForm(WatchRuntime runtime)
    {
        watch=runtime;
        center=(StringFormat)near.Clone();center.Alignment=StringAlignment.Center;
        right=(StringFormat)near.Clone();right.Alignment=StringAlignment.Far;
        AutoScaleMode=AutoScaleMode.None;
        Text="Wrist Lab   ·   MixMic "+watch.Version+"   —   "+Path.GetFileName(watch.PathName);
        Icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        StartPosition=FormStartPosition.CenterScreen;
        MinimumSize=new Size(880,640);
        var area=Screen.PrimaryScreen.WorkingArea;
        float scale=Math.Min(1,Math.Min((area.Width-32f)/W,(area.Height-70f)/H));
        ClientSize=new Size((int)(W*scale),(int)(H*scale));
        DoubleBuffered=true;ResizeRedraw=true;KeyPreview=true;
        BackColor=ColorOf(Paper);
        AllowDrop=true;
        DragEnter+=(_,e)=>{if(e.Data.GetDataPresent(DataFormats.FileDrop))e.Effect=DragDropEffects.Copy;};
        DragDrop+=(_,e)=>{
            if(e.Data.GetData(DataFormats.FileDrop) is string[] files && files.Length==1)Switch(files[0]);
        };
        timer.Tick+=(_,__)=>RefreshFrame();
        Shown+=(_,__)=>timer.Start();
        Deactivate+=(_,__)=>ReleasePointer();
    }
    void Switch(string file)
    {
        if(string.IsNullOrEmpty(file))return;
        Next=file;Close();
    }
    void RefreshFrame()
    {
        if(WindowState==FormWindowState.Minimized)return;
        long tick=WatchRuntime.Now;
        if(message!="" && tick>messageUntil){message="";Invalidate();}
        if(frozen)return;
        bool changed=watch.Render(tick);
        if(changed)
        {
            double cost=(WatchRuntime.Now-tick)*1000.0/Stopwatch.Frequency;
            avg=avg==0?cost:avg*.9+cost*.1;
            frames++;
            if(texture.IsEmpty)Invalidate();
            else
            {
                var part=watch.Dirty;
                float sx=texture.Width/watch.Image.Width,sy=texture.Height/watch.Image.Height;
                InvalidateLogical(new RectangleF(texture.X+part.X*sx,texture.Y+part.Y*sy,part.Width*sx,part.Height*sy));
            }
        }
        if(tick>=nextControls)
        {
            nextControls=tick+Stopwatch.Frequency/8;
            var state=(watch.Screen,watch.Capsule,watch.Starting,watch.Playing,watch.Song,watch.SessionLabel,
                watch.NotificationCount,watch.DiscordStatus,watch.HasLyrics);
            if(state!=controls){controls=state;Invalidate();}
        }
        if(tick-lastSample>=Stopwatch.Frequency)
        {
            draws=lastSample==0?0:(int)Math.Round(frames*(double)Stopwatch.Frequency/(tick-lastSample));
            frames=0;lastSample=tick;Invalidate();
        }
    }
    void InvalidateLogical(RectangleF r)
    {
        float s=ScaleFactor;
        var area=new RectangleF((ClientSize.Width-W*s)*.5f+r.X*s,(ClientSize.Height-H*s)*.5f+r.Y*s,r.Width*s,r.Height*s);
        Invalidate(Rectangle.Inflate(Rectangle.Round(area),3,3));
    }
    protected override void Dispose(bool disposing)
    {
        if(disposing)
        {
            timer.Dispose();grid?.Dispose();tips.Dispose();near.Dispose();right.Dispose();center.Dispose();
            foreach(var font in fonts.Values)font.Dispose();
        }
        base.Dispose(disposing);
    }
    float ScaleFactor=>Math.Min(ClientSize.Width/(float)W,ClientSize.Height/(float)H);
    internal PointF Logical(Point point)
    {
        float s=ScaleFactor;
        return new PointF((point.X-(ClientSize.Width-W*s)*.5f)/s,(point.Y-(ClientSize.Height-H*s)*.5f)/s);
    }
    internal PointF? ToWatch(PointF p)
    {
        if(!texture.Contains(p))return null;
        return new PointF((p.X-texture.Left)*watch.Image.Width/texture.Width,
            (p.Y-texture.Top)*watch.Image.Height/texture.Height);
    }
    static Color ColorOf(int rgb)=>Color.FromArgb(255,(rgb>>16)&255,(rgb>>8)&255,rgb&255);
    Font FontFor(int px,bool strong,bool symbol)
    {
        var key=(px,strong,symbol);
        if(!fonts.TryGetValue(key,out var f))
            fonts[key]=f=new Font(symbol?"Segoe MDL2 Assets":strong?"Segoe UI Semibold":"Segoe UI",px,FontStyle.Regular,GraphicsUnit.Pixel);
        return f;
    }
    static GraphicsPath Round(RectangleF r,float radius)
    {
        float d=Math.Min(Math.Min(r.Width,r.Height),radius*2);
        var p=new GraphicsPath();
        p.AddArc(r.X,r.Y,d,d,180,90);p.AddArc(r.Right-d,r.Top,d,d,270,90);
        p.AddArc(r.Right-d,r.Bottom-d,d,d,0,90);p.AddArc(r.Left,r.Bottom-d,d,d,90,90);p.CloseFigure();
        return p;
    }
    static void Fill(Graphics g,RectangleF rect,int color,float r=24)
    {
        using var shape=Round(rect,r);
        using var ink=new SolidBrush(ColorOf(color));g.FillPath(ink,shape);
    }
    void Label(Graphics g,string value,int px,int color,RectangleF box,bool strong=false,StringFormat align=null,bool icon=false)
    {
        using var ink=new SolidBrush(ColorOf(color));
        g.DrawString(value,FontFor(px,strong,icon),ink,box,align??near);
    }
    void Symbol(Graphics g,string glyph,float x,float y,int size,int color)
        =>Label(g,glyph,size,color,new RectangleF(x-19,y-20,38,40),false,center,true);
    void Button(Graphics g,string id,string label,RectangleF rect,bool selected=false,bool enabled=true,
        string glyph="",string tip="",bool primary=false)
    {
        buttons.Add((id,rect,enabled?tip:watch.Live && tip!=""?tip:"Indisponible dans cette version de MixMic",enabled));
        bool hover=enabled && hot==id, press=enabled && down==id;
        int bg=!enabled?0x282933:primary?Purple:selected?0x504274:hover?0x424350:Tile;
        int fg=!enabled?0x89899b:primary?OnPurple:selected?0xefe6ff:TextColor;
        if(press)rect.Inflate(-2,-2);
        Fill(g,rect,bg,press?9:primary || selected?24:15);
        if(focus==id || (hover && (selected || primary)))
        {
            using var outline=Round(RectangleF.Inflate(rect,-1,-1),17);
            using var pen=new Pen(ColorOf(focus==id?Mint:TextColor),2);
            g.DrawPath(pen,outline);
        }
        if(glyph!="")Symbol(g,glyph,rect.X+(label==""?rect.Width*.5f:23),rect.Y+rect.Height*.5f,18,fg);
        if(label!="")
        {
            if(glyph!=""){rect.X+=27;rect.Width-=32;}
            Label(g,label,16,fg,rect,true,center);
        }
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        float s=ScaleFactor;
        var g=e.Graphics;
        using(var fill=new SolidBrush(ColorOf(Paper)))g.FillRectangle(fill,e.ClipRectangle);
        g.TranslateTransform((ClientSize.Width-W*s)*.5f,(ClientSize.Height-H*s)*.5f);g.ScaleTransform(s,s);
        // Most frames only replace a piece of the native transparent texture.
        // Keep the surrounding controls and their hit targets intact.
        if(!texture.IsEmpty && RectangleF.Inflate(texture,7,7).Contains(g.VisibleClipBounds))
        {
            g.SmoothingMode=SmoothingMode.AntiAlias;
            g.InterpolationMode=InterpolationMode.Bilinear;
            DrawGrid(g);DrawTexture(g);return;
        }
        DrawScene(g);
    }

    internal void DrawScene(Graphics g)
    {
        buttons.Clear();
        g.SmoothingMode=SmoothingMode.AntiAlias;
        g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;
        g.InterpolationMode=InterpolationMode.HighQualityBilinear;
        Fill(g,new RectangleF(24,22,54,54),Purple,19);
        using(var line=new Pen(ColorOf(OnPurple),4.4f){StartCap=LineCap.Round,EndCap=LineCap.Round})
            for(int i=0;i<5;i++)
            {
                float height=new[]{4,10,15,8,4}[i];
                g.DrawLine(line,37+7*i,49-height,37+7*i,49+height);
            }
        Label(g,"Wrist Lab",28,TextColor,new RectangleF(94,16,190,39),true);
        Label(g,"MixMic "+watch.Version+"   ·   "+(watch.Island?"Smart Island":watch.Glance?"Smart Glance":"Montre VR"),
            14,Muted,new RectangleF(95,54,320,24));
        Button(g,"live","En direct",new RectangleF(315,26,113,43),watch.Live,tip:"Données de ce PC, SteamVR et Equicord");
        Button(g,"demo","Démo",new RectangleF(435,26,89,43),!watch.Live,tip:"Passer aux événements simulés");
        Label(g,Path.GetFileName(watch.PathName),14,Muted,new RectangleF(536,24,112,48),false,center);
        buttons.Add(("file",new RectangleF(536,23,112,48),watch.PathName,false));
        Button(g,"capture","Capture PNG",new RectangleF(661,24,146,47),glyph:"\uE722",tip:"Enregistrer la texture en taille réelle · Ctrl+S");
        Button(g,"reload","Recharger",new RectangleF(817,24,133,47),glyph:"\uE72C",tip:"Relire le même fichier · F5");
        Button(g,"open","Autre version",new RectangleF(960,24,176,47),glyph:"\uE8B7",tip:"Choisir un fichier MixMic.exe ou ZIP · Ctrl+O",primary:true);
        DrawStage(g);
        DrawControls(g);
    }

    void DrawGrid(Graphics g)
    {
        if(grid==null || gridBright!=bright)
        {
            grid?.Dispose();gridBright=bright;
            grid=new Bitmap(610,712,PixelFormat.Format32bppPArgb);
            using var layer=Graphics.FromImage(grid);
            layer.SmoothingMode=SmoothingMode.AntiAlias;
            Fill(layer,new RectangleF(0,0,610,712),bright?0x535360:0x282934,34);
            using var dot=new SolidBrush(ColorOf(bright?0x707182:0x414151));
            for(int y=155;y<764;y+=22)for(int x=46;x<621;x+=22)layer.FillEllipse(dot,x-24,y-96,2,2);
        }
        if(ScaleFactor==1)g.DrawImageUnscaled(grid,24,96);
        else g.DrawImage(grid,new Rectangle(24,96,610,712));
    }
    void DrawTexture(Graphics g)
    {
        if(watch.Brightness<1)
        {
            using var tint=new System.Drawing.Imaging.ImageAttributes();
            float b=watch.Brightness;
            tint.SetColorMatrix(new System.Drawing.Imaging.ColorMatrix {Matrix00=b,Matrix11=b,Matrix22=b});
            g.DrawImage(watch.Image,Rectangle.Round(texture),0,0,watch.Image.Width,watch.Image.Height,GraphicsUnit.Pixel,tint);
            return;
        }
        if(texture.Size==(SizeF)watch.Image.Size && ScaleFactor==1)g.DrawImageUnscaled(watch.Image,(int)texture.X,(int)texture.Y);
        else g.DrawImage(watch.Image,texture);
    }
    void DrawStage(Graphics g)
    {
        DrawGrid(g);
        Fill(g,new RectangleF(49,115,10,10),frozen?0xffcc88:Mint,5);
        Label(g,frozen?"Image figée":"Rendu natif",15,TextColor,new RectangleF(68,104,168,30),true);
        Label(g,watch.Image.Width+" × "+watch.Image.Height+" px",14,TextColor,new RectangleF(234,99,190,30),false,center);
        Button(g,"contrast",bright?"Fond gris":"Fond clair",new RectangleF(494,103,116,32),bright,true,"\uE706","Changer uniquement la scène autour de la montre");
        float zoom=Math.Min(560f/watch.Image.Width,640f/watch.Image.Height);
        float w=watch.Image.Width*zoom,h=watch.Image.Height*zoom;
        texture=new RectangleF(329-w/2,450-h/2,w,h);
        DrawTexture(g);
        string info=message!=""?message:watch.Fallback!=""?watch.Fallback:native!=""?native:"Clique sur la montre pour interagir";
        Label(g,info,14,message!=""?Mint:TextColor,new RectangleF(49,770,337,32),true);
        Label(g,draws==0?"Image stable":$"{draws} rendus/s    ·    {avg:F2} ms",14,Muted,new RectangleF(394,770,211,32),false,right);
    }

    void Heading(Graphics g,string title,int y,string caption)
    {
        Label(g,title,22,TextColor,new RectangleF(676,y,228,34),true);
        Label(g,caption,14,Muted,new RectangleF(878,y+2,235,31),false,right);
    }
    void DrawControls(Graphics g)
    {
        const int x=654;
        Fill(g,new RectangleF(x,96,482,249),Surface,31);
        Heading(g,"Montre",113,watch.Live?watch.VrStatus:"Écrans et animations");
        string page=watch.Screen;
        bool home=page=="Player" && !watch.Capsule && !watch.Starting;
        void Key(int col,int row,string id,string text,bool selected=false,bool enabled=true,string tip="")
            =>Button(g,id,text,new RectangleF(675+col*149,160+row*58,141,49),selected,enabled,tip:tip);
        Key(0,0,"home","Lecteur",home,true,"Retour à l’accueil · Échap");
        Key(1,0,"font",watch.ClockName,false,watch.CanFont,"Changer la police de l’horloge dans l’aperçu");
        Key(2,0,"words","Paroles",page=="Words",watch.Words && (!watch.Live || watch.HasLyrics),watch.Live?"Activer LRCLIB et attendre les paroles synchronisées":"");
        Key(0,1,"batteries","Trackers",page=="Batteries",watch.Trackers);
        Key(1,1,"volume","Volume",page=="Volume",watch.Tools);
        Key(2,1,"chrono","Chrono",page=="Timer",watch.Tools);
        Key(0,2,"intro","Démarrage",watch.Starting,watch.Entrance && !watch.Reduced);
        Key(1,2,"wake","Réveil",false,watch.Entrance && !watch.Reduced);
        Key(2,2,"freeze",frozen?"Reprendre":"Figer l’image",frozen,true,"Figer le rendu pour l’inspecter · Espace");

        Fill(g,new RectangleF(x,360,482,227),Surface,31);
        Heading(g,watch.Live?"Lecteur":"Événements",375,watch.Live?watch.SessionLabel+"   ·   "+watch.MeterStatus:"Données simulées");
        var art=new RectangleF(677,423,65,65);
        if(!watch.Live)buttons.Add(("art",art,"Charger une pochette PNG ou JPEG",watch.Covers));
        using(var mask=Round(art,hot=="art"?30:19))
        {
            var state=g.Save();
            g.SetClip(mask,CombineMode.Intersect);
            if(watch.Cover!=null)g.DrawImage(watch.Cover,art);
            else Fill(g,art,Tile);
            if((hot=="art" && !watch.Live) || watch.Cover==null)
            {
                using var veil=new SolidBrush(Color.FromArgb(152,0,0,0));g.FillRectangle(veil,art);
                Symbol(g,watch.Live?"\uE8D6":"\uE7C3",709,455,24,TextColor);
            }
            g.Restore(state);
        }
        Label(g,watch.Song,19,TextColor,new RectangleF(757,427,174,29),true);
        Label(g,watch.Artist,15,Muted,new RectangleF(757,456,172,26));
        Button(g,"prev","",new RectangleF(933,431,51,50),enabled:watch.CanTransport("prev"),glyph:"\uE892",tip:"Titre précédent");
        Button(g,"play","",new RectangleF(991,425,65,62),enabled:watch.CanTransport("play"),glyph:watch.Playing?"\uE769":"\uE768",tip:"Lecture / Pause",primary:true);
        Button(g,"next","",new RectangleF(1063,431,51,50),enabled:watch.CanTransport("next"),glyph:"\uE893",tip:"Titre suivant · N");
        if(watch.Live)
        {
            void SourceButton(string id,string label,string status,int bx,int width,bool on,string tip)
            {
                var rect=new RectangleF(bx,506,width,62);
                bool enabled=id!="vrc" || watch.CanVrChat;
                buttons.Add((id,rect,enabled?tip:"Indisponible dans cette version",enabled));
                Fill(g,rect,hot==id?0x474459:on?0x333343:Tile,16);
                Label(g,label,16,TextColor,new RectangleF(bx,512,width,23),true,center);
                Label(g,status,13,on?Mint:Muted,new RectangleF(bx,536,width,23),false,center);
                if(focus==id)
                {
                    using var outline=Round(RectangleF.Inflate(rect,-1,-1),17);
                    using var pen=new Pen(ColorOf(Mint),2);g.DrawPath(pen,outline);
                }
            }
            SourceButton("player","Source",watch.PreferSpotify?"Spotify":"Windows",675,94,true,
                "Alterner entre la session choisie par Windows et Spotify en priorité");
            SourceButton("online","LRCLIB",!watch.OnlineLyrics?"Désactivé":watch.HasLyrics?"Synchronisé":"Activé",775,99,watch.OnlineLyrics,
                "Paroles en ligne · Activer ou désactiver LRCLIB");
            SourceButton("discord","Discord"+(watch.NotificationCount>0?" · "+watch.NotificationCount:""),
                watch.DiscordStatus,880,124,watch.Listening,
                "XSOverlay · 127.0.0.1:42071 · Réception directe ou via MixMic");
            SourceButton("vrc","VRChat",watch.GameStatus,1010,104,watch.VrChatOn,
                "Lire les nouveaux boops, invitations et demandes d’amis du journal local");
        }
        else
        {
            Button(g,"low",watch.Low?"Réinitialiser":"Batterie 12 %",new RectangleF(675,513,119,51),watch.Low,watch.Trackers,tip:"Niveau au pied gauche · B");
            Button(g,"charge",new[]{"Brancher","Charge 100 %","Débrancher"}[watch.Charge],new RectangleF(801,513,119,51),watch.Charge>0,watch.Trackers,tip:"Début de charge, batterie pleine puis débranchement · R");
            Button(g,"lost",watch.Lost?"Rétablir":"Perte",new RectangleF(927,513,88,51),watch.Lost,watch.CanSignal,tip:"Suivi du tracker à la taille · T");
            Button(g,"message","Message",new RectangleF(1022,513,92,51),watch.CurrentNotice=="Message",watch.Island,tip:"Simuler une notification XSOverlay · M");
        }

        Fill(g,new RectangleF(x,602,482,206),Surface,31);
        if(watch.Live)Heading(g,"Apparence",618,"Réglages temporaires");
        else
        {
            Button(g,"boop","Boop",new RectangleF(675,612,94,40),enabled:watch.CanVrChat);
            Button(g,"invite","Invitation",new RectangleF(776,612,119,40),enabled:watch.CanVrChat);
            Button(g,"requestInvite","Demande d’invitation",new RectangleF(902,612,212,40),enabled:watch.CanVrChat);
        }
        string[] styles={"Musical","Analogique","Numérique","Minimal"};
        string[] effects={"Aucun","Onde","Spectre","Orbite"};
        Button(g,"face","Cadran · "+styles[watch.Face],new RectangleF(675,662,216,51),false,watch.Faces,tip:"Passer au cadran suivant");
        Button(g,"visual","Audio · "+effects[watch.Visual],new RectangleF(900,662,214,51),false,watch.HasVisual,tip:"Changer de visualiseur");
        Button(g,"night","Nuit",new RectangleF(675,725,114,55),watch.Night,watch.Lights,"\uE708");
        Button(g,"amoled","AMOLED",new RectangleF(798,725,134,55),watch.Amoled,watch.Black,tip:"Pour le cadran complet. Smart Island garde son fond noir.");
        Button(g,"reduce","Mouvement réduit",new RectangleF(941,725,173,55),watch.Reduced,watch.HasFrames);
    }

    void Toast(string text){message=text;messageUntil=WatchRuntime.Now+2*Stopwatch.Frequency;Invalidate();}
    void RunAction(string id)
    {
        if(id=="" || (id=="capsule" ? !watch.Glance : !buttons.Exists(b=>b.Id==id && b.Active)))return;
        if(id=="reload"){Switch(watch.PathName);return;}
        if(id=="open"){Switch(Program.Choose(this));return;}
        if(id=="freeze"){frozen=!frozen;Invalidate();return;}
        if(id=="contrast"){bright=!bright;Invalidate();return;}
        if(id=="capture")
        {
            using var png=new SaveFileDialog { Filter="Image PNG|*.png",DefaultExt="png",RestoreDirectory=true,
                FileName="MixMic-"+watch.Version+"-"+DateTime.Now.ToString("yyyyMMdd-HHmmss")+".png"};
            using var snapshot=new Bitmap(watch.Image);
            if(png.ShowDialog(this)==DialogResult.OK)
            {
                try {snapshot.Save(png.FileName,ImageFormat.Png);Toast("Capture PNG enregistrée");}
                catch(Exception e){MessageBox.Show(this,e.Message,"Capture impossible");}
            }
            return;
        }
        frozen=false;
        if(id=="online")
        {
            if(watch.OnlineLyrics)watch.ToggleLyrics(false);
            else if(MessageBox.Show(this,"LRCLIB recevra le titre, l’artiste, l’album et la durée des morceaux lus pendant cette session. Activer les paroles en ligne ?","Paroles en direct",MessageBoxButtons.YesNo,MessageBoxIcon.Question)==DialogResult.Yes)
                watch.ToggleLyrics(true);
        }
        else if(id=="art")
        {
            using var art=new OpenFileDialog{Title="Choisir une pochette",Filter="Pochettes|*.jpg;*.jpeg;*.png",RestoreDirectory=true};
            if(art.ShowDialog(this)==DialogResult.OK)
                try {watch.Artwork(art.FileName);}
                catch(Exception e){MessageBox.Show(this,e.GetBaseException().Message,"Image illisible");}
        }
        else watch.Action(id);
        if((id=="lost" || id=="low" || id=="charge") && !watch.Island)watch.Action("batteries");
        RefreshFrame();Invalidate();
    }
    void ReleasePointer()
    {
        if(dragging){watch.Release();dragging=false;}
        down="";Capture=false;
        if(!IsDisposed)Invalidate();
    }
    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        mouse=Logical(e.Location);
        var button=buttons.Find(b=>b.Box.Contains(mouse));
        if(hot!=button.Id)
        {
            hot=button.Id;tips.SetToolTip(this,button.Tip??"");Invalidate();
        }
        var p=ToWatch(mouse);
        watch.Pointer(frozen?null:p,dragging);
        var line=p.HasValue?$"{(int)p.Value.X}, {(int)p.Value.Y}   ·   "+(watch.Hover!=""?watch.Hover:"texture"):"";
        if(line!=native){native=line;InvalidateLogical(new RectangleF(49,770,337,32));}
        Cursor=button.Active || watch.Hover!=""?Cursors.Hand:Cursors.Default;
    }
    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);hot=native="";watch.Pointer(null,false);Invalidate();
    }
    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if(e.Button!=MouseButtons.Left)return;
        focus="";
        var p=Logical(e.Location);
        var button=buttons.Find(b=>b.Box.Contains(p));
        if(button.Active){down=button.Id;Invalidate();return;}
        if(ToWatch(p) is PointF pos && !frozen)
        {
            dragging=true;Capture=true;watch.Hint="";watch.Press(pos);
            if(watch.Hint!="")Toast(watch.Hint);
            RefreshFrame();
        }
    }
    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if(e.Button!=MouseButtons.Left)return;
        string id=down;
        ReleasePointer();
        if(id!="" && buttons.Exists(b=>b.Id==id && b.Box.Contains(Logical(e.Location))))RunAction(id);
    }
    protected override bool ProcessCmdKey(ref Message msg,Keys key)
    {
        if(key==Keys.Tab || key==(Keys.Shift|Keys.Tab))
        {
            var active=buttons.FindAll(b=>b.Active);
            if(active.Count==0)return true;
            int idx=active.FindIndex(b=>b.Id==focus);
            int next=idx<0?0:(idx+active.Count+(key==Keys.Tab?1:-1))%active.Count;
            focus=active[next].Id;Invalidate();return true;
        }
        string action=key switch{
            Keys.Enter=>focus, Keys.F5=>"reload",Keys.Escape=>"home",Keys.Space=>"freeze",
            Keys.C=>"capsule",Keys.N=>watch.Live?"":"next",Keys.R=>"charge",Keys.T=>"lost",Keys.B=>"low",Keys.M=>"message",
            Keys.Control|Keys.S=>"capture",Keys.Control|Keys.O=>"open",_=>""};
        if(action!=""){RunAction(action);return true;}
        return base.ProcessCmdKey(ref msg,key);
    }
}
