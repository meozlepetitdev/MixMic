using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;

namespace MixMic;

internal sealed partial class WristView
{
    internal IslandFeed Inbox;
    private IslandNotice notice;
    private bool observing;
    private MotionSpring islandWidth, islandHeight, islandText, islandDetail, islandSwap, tint;
    private string highlightedTracker;
    private int islandTitleSize;
    private string[] messagePages;
    private int messagePage;
    private bool masked;
    private string outgoingBody,outgoingTitle;
    private MotionSpring chargeWave=new(1);
    private int voiceStep;
    private long voiceSample;
    // Sample the existing microphone meter only while the indicator is visible.
    // Quiet frames remain cacheable. Reduced motion uses a binary signal.
    private void StepVoice(long tick,bool reduced,bool visible)
    {
        int next=0;
        if(visible && engine.MicFound && !engine.VoiceMuted)
        {
            if(tick>=voiceSample && tick-voiceSample<Stopwatch.Frequency/15)return;
            voiceSample=tick;
            float peak=engine.VoicePeak;
            if(peak>(voiceStep>0?.019f:.037f))
                next=reduced?4:1+(int)(7*Unit((float)Math.Sqrt(peak)*1.5f));
        }
        else voiceSample=0;
        if(voiceStep!=next){voiceStep=next;hasImage=false;}
    }

    private void DrawVoiceDot(Graphics g,float x,float y,Color ink)
    {
        if(voiceStep==0)return;
        float radius=3+voiceStep*.44f;
        g.FillEllipse(Brushes.Black,x-radius-2,y-radius-2,2*radius+4,2*radius+4);
        using var paint=new SolidBrush(ink);
        g.FillEllipse(paint,x-radius,y-radius,2*radius,2*radius);
    }

    private void StartCharge(long now,bool reduced)
    {
        chargeWave.Snap(1);
        if(reduced || notice?.Kind!=IslandKind.Power || notice.Glyph!="charge")return;
        chargeWave.Snap(0);
        chargeWave.Retarget(1,new SpringSpec(80f,1f),now+Stopwatch.Frequency/5,.002f);
    }
    private static readonly StringFormat MessageFormat=new StringFormat(StringFormat.GenericTypographic)
        {LineAlignment=StringAlignment.Center,FormatFlags=StringFormatFlags.LineLimit,Trimming=StringTrimming.None};
    private bool titleWasCompact;
    private ExpressiveTheme previousTint, targetTint, paintedTint;
    private bool IslandMoving=>islandWidth.IsActive || islandHeight.IsActive || islandText.IsActive || islandDetail.IsActive || islandSwap.IsActive || tint.IsActive || albumMorph.IsActive || chargeWave.IsActive;
    private static readonly RectangleF Banner=new RectangleF(10,8,396,120);
    private const float BannerRadius=58;
    private bool IslandShown=>notice!=null && screen!=Screen.Placement && !Starting && !Waking && !Folding;
    internal bool HasIslandSurface=>Capsule || IslandShown || Sleeping || Ambient || MiniPlayer;
    private bool controlsReady,wasMuted,wasSending,wasRunning;
    internal bool WristHidden;
    private bool AnnounceControls => Settings.SmartGlance && (WristHidden || shellHeight.Target==0);
    private long nextControlCheck;
    private string announcedUpdate;

    internal void ObserveIsland(long now)
    {
        if(Inbox==null)return;
        observing=true;
        bool announce=AnnounceControls;
        Inbox.Observe(media.Now,Devices,now,announce);
        if(now<nextControlCheck)return;
        nextControlCheck=now+Stopwatch.Frequency/8;
        if(controlsReady)
        {
            if(announce && engine.MicFound && engine.VoiceMuted!=wasMuted)
                Inbox.Status("mic","MIXMIC",engine.VoiceMuted?L.T("Micro coupé","Mic muted"):L.T("Micro actif","Mic on"),
                    "",engine.VoiceMuted?"mic-off":"mic",now,.15);
            if(announce && engine.Enabled!=wasSending)
                Inbox.Status("send","MIXMIC",engine.Enabled?L.T("Envoi actif","Sending"):L.T("Envoi coupé","Sending off"),
                    "","source",now,.15);
            if(timer.IsRunning!=wasRunning)
                Inbox.Status("timer",L.T("CHRONO","TIMER"),timer.IsRunning?L.T("En cours","Running"):L.T("En pause","Paused"),
                    timer.Elapsed.ToString(@"hh\:mm\:ss"),"timer",now);
        }
        if(!string.IsNullOrEmpty(UpdateVersion) && UpdateVersion!=announcedUpdate)
            Inbox.Status("version","MIXMIC",L.T("Mise à jour","Update"),UpdateVersion,"up",now);
        announcedUpdate=UpdateVersion;
        controlsReady=true;
        wasMuted=engine.VoiceMuted;wasSending=engine.Enabled;wasRunning=timer.IsRunning;
    }

    internal void ResetIsland()
    {
        if(!observing && notice==null)return;
        observing=false;
        controlsReady=false;
        nextControlCheck=0;
        Inbox?.Clear();
        ClearNotice();
    }

    private void ClearNotice()
    {
        notice?.DisposeAvatar();
        notice=null;
        outgoingBody=outgoingTitle=null;
        chargeWave.Snap(1);
        islandTitleSize=0;
        messagePages=null;messagePage=0;
        Inbox?.Dismiss();
        islandHeight.Snap(0);
        islandWidth.Snap(0);
        islandText.Snap(0);
        islandDetail.Snap(0);
        islandSwap.Snap(1);
        hasImage=false;
    }

    private void ActOnNotice()
    {
        if(!IslandShown)return;
        var item=notice;
        if(item.Kind>=IslandKind.Power)
        {
            if(Sleeping)Click("wake");
            ClearNotice();
            if(screen!=Screen.Player)ChangeScreen(Screen.Player);
            Click("trackers");
            int index=Array.FindIndex(Devices,d=>IslandFeed.Id(d)==item.DeviceId);
            if(index>=0)
            {
                batteryPage=index/DevicesPerPage;
                highlightedTracker=item.DeviceId;
            }
        }
        else if(messagePages!=null && messagePage+1<messagePages.Length)
        {
            messagePage++;
            long now=Stopwatch.GetTimestamp();
            Inbox.Extend(now);
            if(!MotionPreferences.Reduced)
            {
                islandDetail.Snap(0);
                islandDetail.Retarget(1,MotionTokens.WearEffectsDefault,now);
            }
            hasImage=false;
        }
        else if(item.Kind==IslandKind.Song && Capsule)
        {
            ClearNotice();
            SetExpanded(true,Stopwatch.GetTimestamp(),MotionPreferences.Reduced);
        }
        else
        {
            Inbox.Dismiss(entireBurst:true);
            if(Capsule)expandAt=-1;
        }
    }

    private ExpressiveTheme IslandTheme(DateTime time,long now,bool reduced)
    {
        StepAlbum(now,reduced || Starting || Adjusting);
        var next=ExpressiveTheme.AtWrist(time);
        if(Settings.IslandColors && !night && media.CoverPalette is ExpressiveTheme palette)
            next=ExpressiveTheme.ForWrist(palette);
        if(next!=targetTint)
        {
            previousTint=paintedTint;
            targetTint=next;
            tint.Snap(0);
            tint.Retarget(1,MotionTokens.WearEffectsSlow,now);
        }
        if(reduced || previousTint==null || night)tint.Snap(1);
        tint.Advance(now);
        return paintedTint=tint.IsActive ? ExpressiveTheme.Transition(previousTint,next,tint.Value) : next;
    }

    private void StepIsland(long now,bool reduced)
    {
        if(Inbox==null)return;
        if(masked!=Settings.Streamer)
        {
            outgoingBody=outgoingTitle=null;
            masked=Settings.Streamer;messagePages=null;messagePage=0;hasImage=false;
        }
        if(!AnnounceControls && Inbox.ControlsPending)Inbox.DropControls();
        if((notice?.Key=="timer" || notice?.Kind==IslandKind.Song && timer.IsRunning) && timerSecond!=(long)timer.Elapsed.TotalSeconds)
        {
            timerSecond=(long)timer.Elapsed.TotalSeconds;
            hasImage=false;
        }
        if(!Settings.SmartIsland || screen==Screen.Placement || Starting || Waking || Folding)
        {
            if(notice!=null)ClearNotice();
            return;
        }
        if(notice!=null && islandWidth.Target!=0)
        {
            var update=Inbox.RefreshGroup(now);
            if(Inbox.ShouldClose(now))
            {
                var sibling=Inbox.Take(now,sameSurface:true);
                if(sibling==null)MorphNotice(false,now,reduced);
                else update=sibling;
            }
            if(update!=null)
            {
                // Preserve just the visible strings of the same burst, never an old
                // avatar, unmasked text in streamer mode or a preempted alert.
                outgoingTitle=outgoingBody=null;
                if(!reduced && update.CanGroup && update.Burst!=0 &&
                   update.Burst==notice.Burst && messagePages!=null && messagePages.Length>0)
                {
                    outgoingBody=messagePages[messagePage];
                    outgoingTitle=masked && notice.Social ? notice.MaskedTitle : notice.Title;
                }
                notice=update;
                StartCharge(now,reduced);
                messagePages=null;messagePage=0;islandTitleSize=0;hasImage=false;
                if(!reduced && update.Kind!=IslandKind.Song)
                {
                    // The silhouette and clock stay put. Only the new content
                    // settles and the counter pulses, without flashing to black.
                    islandSwap.Snap(0);
                    islandSwap.Retarget(1,MotionTokens.WearEffectsDefault,now);
                }
            }
        }
        if(reduced)islandSwap.Snap(1);
        islandSwap.Advance(now);
        if(!islandSwap.IsActive)outgoingTitle=outgoingBody=null;
        if(reduced || islandWidth.Target==0)chargeWave.Snap(1);
        chargeWave.Advance(now);
        if(reduced && IslandMoving)MorphNotice(islandWidth.Target>0,now,true);
        islandWidth.Advance(now);
        islandHeight.Advance(now);
        islandText.Advance(now);
        islandDetail.Advance(now);
        if(notice!=null && islandWidth.Target==0 && !islandWidth.IsActive && !islandHeight.IsActive && !islandText.IsActive && !islandDetail.IsActive)
            ClearNotice();
        if(notice==null && (notice=Inbox.Take(now))!=null)
        {
            islandSwap.Snap(1);
            StartCharge(now,reduced);
            MorphNotice(true,now,reduced);
        }
        if(notice!=null && expandAt>=0)expandAt=now+(long)(.7*Stopwatch.Frequency);
    }

    private void MorphNotice(bool open,long now,bool instant)
    {
        float to=open?1:0;
        void Set(ref MotionSpring spring,SpringSpec spec,double delay)
        {
            if(instant)spring.Snap(to);
            else spring.Retarget(to,spec,now+(long)(delay*Stopwatch.Frequency));
        }
        Set(ref islandWidth,MotionTokens.WearSpatialSlow,open?0:.10);
        Set(ref islandHeight,MotionTokens.WearSpatialDefault,open?.05:.07);
        Set(ref islandText,MotionTokens.WearEffectsDefault,open?.13:.018);
        Set(ref islandDetail,MotionTokens.WearEffectsDefault,open?.20:0);
        hasImage=false;
    }

    private static void DrawLocator(Graphics g,BodySlot slot,float x,float y,float scale,Color color,Color text)
    {
        var state=g.Save();
        g.TranslateTransform(x,y);
        g.ScaleTransform(scale,scale);
        using var limb=new Pen(Color.FromArgb(210,text),4.8f){StartCap=LineCap.Round,EndCap=LineCap.Round,LineJoin=LineJoin.Round};
        using var head=new SolidBrush(text);
        g.FillEllipse(head,-6.5f,-34,13,13);
        g.DrawLines(limb,new[]{new Point(-22,6),new Point(-18,-9),new Point(-11,-15),new Point(11,-15),new Point(18,-9),new Point(22,6)});
        g.DrawLine(limb,0,-15,0,6);
        g.DrawLines(limb,new[]{new Point(-11,30),new Point(-8,7),new Point(8,7),new Point(11,30)});
        int side=slot==BodySlot.LeftFoot || slot==BodySlot.LeftShoulder || slot==BodySlot.LeftElbow || slot==BodySlot.LeftKnee ? -1:1;
        Point pin=slot switch {
            BodySlot.LeftFoot or BodySlot.RightFoot=>new Point(11*side,30),
            BodySlot.LeftKnee or BodySlot.RightKnee=>new Point(9*side,18),
            BodySlot.LeftShoulder or BodySlot.RightShoulder=>new Point(11*side,-15),
            BodySlot.LeftElbow or BodySlot.RightElbow=>new Point(18*side,-9),
            BodySlot.Chest=>new Point(0,-10), _=>new Point(0,6)};
        if(slot!=BodySlot.None)
        {
            using var ink=new SolidBrush(color);
            g.FillEllipse(Brushes.Black,pin.X-11,pin.Y-11,22,22);
            g.FillEllipse(ink,pin.X-8,pin.Y-8,16,16);
            g.FillEllipse(Brushes.Black,pin.X-3,pin.Y-3,6,6);
        }
        g.Restore(state);
    }

    private static void DrawIslandDial(Graphics g,float x,float y,float radius,float fraction,Color accent)
    {
        if(radius<4 || accent.A==0)return;
        var ring=new RectangleF(x-radius,y-radius,2*radius,2*radius);
        using var pen=new Pen(Color.FromArgb(accent.A*72/255,accent),4){StartCap=LineCap.Round,EndCap=LineCap.Round};
        float sweep=Unit(fraction)*360;
        // GDI+ can reject a vanishing round-capped arc during dismissal.
        // Skip segments shorter than one texture pixel, regardless of radius.
        float minArc=57.296f/radius;
        if(336-sweep>=minArc)g.DrawArc(pen,ring,sweep-78,336-sweep);
        pen.Color=accent;
        if(sweep>=360-minArc)g.DrawEllipse(pen,ring);
        else if(sweep>=minArc)g.DrawArc(pen,ring,-90,sweep);
    }

    private static void DrawNoticeAvatar(Graphics g,Bitmap avatar,float x,float y,float radius,float opacity)
    {
        if(avatar==null || radius<2)return;
        var bounds=new RectangleF(x-radius,y-radius,radius*2,radius*2);
        var state=g.Save();
        try
        {
            using var clip=new GraphicsPath();
            clip.AddEllipse(bounds);
            g.SetClip(clip,CombineMode.Intersect);
            g.InterpolationMode=InterpolationMode.HighQualityBicubic;
            if(opacity>=.999f)g.DrawImage(avatar,bounds);
            else
            {
                using var attributes=new ImageAttributes();
                var matrix=new ColorMatrix { Matrix33=Unit(opacity) };
                attributes.SetColorMatrix(matrix,ColorMatrixFlag.Default,ColorAdjustType.Bitmap);
                g.DrawImage(avatar,Rectangle.Round(bounds),0,0,avatar.Width,avatar.Height,GraphicsUnit.Pixel,attributes);
            }
        }
        finally { g.Restore(state); }
        using var edge=new Pen(Color.FromArgb((int)(150*Unit(opacity)),Color.Black),Math.Max(1.2f,radius*.055f));
        g.DrawEllipse(edge,bounds);
    }

    private static string[] Paginate(Graphics g,string text,int size,float width,float height)
    {
        var pages=new System.Collections.Generic.List<string>();
        var font=Panel.GetFont(size,1);
        while(!string.IsNullOrEmpty(text))
        {
            g.MeasureString(text,font,new SizeF(width,height),MessageFormat,out int count,out _);
            if(count<=0 || count>=text.Length){pages.Add(text);break;}
            if(char.IsHighSurrogate(text[count-1]))count--;
            if(count==0){pages.Add(text);break;}
            int space=text.LastIndexOf(' ',count-1,count);
            if(space>count*2/3 && !char.IsWhiteSpace(text[count]))count=space;
            pages.Add(text.Substring(0,count).TrimEnd());
            text=text.Substring(count).TrimStart();
        }
        return pages.ToArray();
    }

    private void DrawIsland(Graphics g,ExpressiveTheme theme,DateTime local,Bitmap cover,bool compact,float progress)
    {
        var n=notice;
        bool hide=masked && n.Social && !(n.Source=="VRChat" && n.Title=="VRChat" &&
            (n.Tone==11 || n.Key?.StartsWith("vrc:offline:",StringComparison.Ordinal)==true));
        string title=hide?n.MaskedTitle:n.Title;
        string body=hide?n.MaskedBody:n.Body;
        float w=Unit(islandWidth.Value),h=Unit(islandHeight.Value);
        float gate=Smooth(Unit((w-.52f)*2.1f));
        float payloadOpacity=Unit(n.Opacity);
        float alpha=Unit(islandText.Value)*gate*payloadOpacity,detail=Unit(islandDetail.Value)*gate*payloadOpacity;
        if(compact && !LiveActivity)
        {
            alpha*=Smooth(Unit((h-.45f)*2.8f));
            detail*=Smooth(Unit((h-.68f)*4));
        }
        bool song=n.Kind==IslandKind.Song, tracker=n.Kind>=IslandKind.Power;
        bool message=n.Kind==IslandKind.Message && !string.IsNullOrWhiteSpace(n.Body);
        Color accent=night ? theme.Accent : n.Kind==IslandKind.Battery ? Color.FromArgb(255,200,112) :
            n.Kind==IslandKind.Lost || n.Warning ? Color.FromArgb(255,152,146) :
            n.Call ? Color.FromArgb(131,235,193) : n.Source=="Discord" ? Color.FromArgb(185,193,255) :
            n.Source=="VRChat" ? Color.FromArgb(126,232,240) :
            n.Kind==IslandKind.Restored || (n.Kind==IslandKind.Power && n.Glyph!="battery") ? Color.FromArgb(113,233,193) : theme.Accent;
        var s=g.Save();
        if(compact && LiveActivity)
        {
            DrawLiveActivity(g,theme,local,cover,progress,w,h,alpha,detail);
            g.Restore(s);
            return;
        }
        // BeginWatch already painted the compact capsule. A banner on the full
        // watch must also occlude the wallpaper and dial, even during a slide.
        if(!compact)
        {
            g.TranslateTransform(0,(h-1)*134);
            using var mask=Panel.RoundPath(Banner,BannerRadius);
            g.FillPath(Brushes.Black,mask);
            g.SetClip(mask,CombineMode.Intersect);
        }
        float cy=compact ? H*.5f : Banner.Y+Banner.Height*.5f;
        float shift=compact ? Smooth(Unit((w-.08f)/.92f)):1;
        float iconX=113-(compact?39:42)*shift;
        float focus=Hover=="notice" ? 1.04f : 1;
        float radius=(compact?49:42)*focus;
        if(song || (compact && shift<.42f))
        {
            float diameter=58+((radius-7)*2-58)*h;
            int side=(int)Math.Round(diameter*(song?1:1-Smooth(shift/.42f)));
            if(side>2)DrawCover(g,theme,new Rectangle((int)Math.Round(iconX)-side/2,(int)cy-side/2,side,side),cover,1-shift);
            if(song && progress>=0 && alpha>.01f)
                DrawIslandDial(g,iconX,cy,diameter*.5f+7,progress*alpha,Color.FromArgb((int)(255*alpha),accent));
        }
        else
        {
            float u=compact?Smooth(Unit((shift-.42f)/.58f)):1;
            if(u>.1f)
            {
                float reveal=Unit(islandDetail.Value);
                // Settle the icon just ahead of the second line, including on the full dial.
                float r=radius*u*(.83f+.17f*alpha+.065f*Pulse(alpha));
                if(tracker)
                {
                    if(n.Glyph=="charge")
                    {
                        float wave=Unit(chargeWave.Value);
                        if(chargeWave.IsActive && wave>0 && wave<1)
                        {
                            // Two short, concentric pulses finish on the actual
                            // battery arc. No idle animation during charging.
                            using var ring=new Pen(accent,3);
                            for(int i=0;i<2;i++)
                            {
                                float p=Unit((wave-i*.26f)/.74f);
                                if(p<=0 || p>=1)continue;
                                ring.Color=Color.FromArgb((int)(160*Pulse(p)*alpha),accent);
                                float extent=r*(.48f+.72f*p);
                                g.DrawEllipse(ring,iconX-extent,cy-extent,extent*2,extent*2);
                            }
                        }
                        var boltState=g.Save();
                        g.TranslateTransform(0,r*(.42f*(1-reveal)-.17f*(float)Math.Sin(reveal*Math.PI)-.08f*Pulse(wave)));
                        using var bolt=new SolidBrush(accent);
                        g.FillPolygon(bolt,new[]{new PointF(iconX+r*.17f,cy-r*.68f),new PointF(iconX-r*.44f,cy+r*.09f),
                            new PointF(iconX-r*.04f,cy+r*.09f),new PointF(iconX-r*.17f,cy+r*.68f),
                            new PointF(iconX+r*.44f,cy-r*.09f),new PointF(iconX+r*.04f,cy-r*.09f)});
                        g.Restore(boltState);
                    }
                    else if(n.Glyph!=null)Panel.Glyph(g,n.Glyph,iconX,cy,r*1.12f,accent);
                    else DrawLocator(g,n.Slot,iconX,cy,r/48,accent,theme.Text);
                    if(n.Kind==IslandKind.Battery || n.Kind==IslandKind.Power)
                    {
                        float charge=n.Glyph=="charge"?Smooth(Unit(chargeWave.Value)):1;
                        DrawIslandDial(g,iconX,cy,r,n.Battery*.01f*alpha*charge,accent);
                        if(charge>0 && charge<1)
                        {
                            double angle=(n.Battery*.01*alpha*charge-.25)*Math.PI*2;
                            float size=3.5f*Pulse(charge);
                            using var tip=new SolidBrush(accent);
                            g.FillEllipse(tip,iconX+r*(float)Math.Cos(angle)-size,cy+r*(float)Math.Sin(angle)-size,2*size,2*size);
                        }
                    }
                    else
                    {
                        using var signal=new Pen(accent,4*u){StartCap=LineCap.Round,EndCap=LineCap.Round};
                        for(int i=0;i<2;i++)
                        {
                            float a=180*i+(n.Kind==IslandKind.Restored?62*(1-reveal):0);
                            g.DrawArc(signal,iconX-r,cy-r,r*2,r*2,a-29,n.Kind==IslandKind.Lost?17:58);
                            if(n.Kind==IslandKind.Lost)g.DrawArc(signal,iconX-r,cy-r,r*2,r*2,a+12,17);
                            float b=r*.77f;
                            g.DrawArc(signal,iconX-b,cy-b,b*2,b*2,a-20,40);
                        }
                    }
                }
                else if(n.Kind==IslandKind.Message)
                {
                    if(!hide && n.Avatar!=null)DrawNoticeAvatar(g,n.Avatar,iconX,cy,r-4,u*n.Opacity);
                    else
                    {
                        using var tile=new SolidBrush(Color.FromArgb((int)(49*alpha),accent));
                        g.FillEllipse(tile,iconX-r,cy-r,r*2,r*2);
                        var ink=Color.FromArgb((int)(255*alpha),accent);
                        if(n.Source=="VRChat" && n.Tone==3)
                        {
                            using var outline=new Pen(ink,3.8f*u){LineJoin=LineJoin.Round};
                            float x=r*.55f,y=r*.34f;
                            g.DrawRectangle(outline,iconX-x,cy-y,2*x,2*y);
                            g.DrawLines(outline,new[]{new PointF(iconX-x,cy-y),
                                new PointF(iconX,cy+y*(.52f-2.45f*reveal)),new PointF(iconX+x,cy-y)});
                        }
                        else if(n.Glyph!=null || n.Call)Panel.Glyph(g,n.Call?"vibrate":n.Glyph,iconX,cy,r*1.1f,ink);
                        else if(!string.IsNullOrEmpty(title))
                            Label(g,StringInfo.GetNextTextElement(title).ToUpperInvariant(),32,2,ink,
                                new RectangleF(iconX-r,cy-r,r*2,r*2),Center);
                    }
                    if(r>6 && alpha>.05f)
                    {
                        using var edge=new Pen(Color.FromArgb((int)(190*alpha),accent),3);
                        g.DrawEllipse(edge,iconX-r,cy-r,r*2,r*2);
                        if(n.Count>1)DrawBurstCount(g,n.Count,iconX+r*.62f,cy+r*.62f,accent,alpha);
                    }
                }
                else Panel.Glyph(g,n.Glyph??(n.Warning?"vibrate":"caption"),iconX,cy,r*1.16f,accent);
            }
        }
        if(compact && w<.28f)DrawMiniBars(g,theme,1-Smooth(w/.28f));
        float dy=message?(compact?48:36):compact?33:28;
        WristNumerals.Draw(g,local.ToString("HH':'mm",CultureInfo.InvariantCulture),208+124*shift,
            cy-dy*shift,48-26*shift,.25f+.42f*shift+.26f*Pulse(shift),theme.Text,accent);

        if(alpha>.001f)
        {
            Color Ink(Color c)=>Color.FromArgb((int)(255*alpha),c);
            Color Detail(Color c)=>Color.FromArgb((int)(255*detail),c);
            float left=compact?139:129;
            float y=cy+14*(1-alpha)-2.5f*Pulse(alpha)+(outgoingBody==null?6*(1-islandSwap.Value):0);
            string source=n.Source??(tracker?"TRACKER":"MIXMIC");
            if(n.Mixed)source=L.T("Dernier · ","Latest · ")+source;
            if(message)
            {
                int size=compact?20:18;
                float height=compact?56:48;
                float width=366-left;
                messagePages??=Paginate(g,body,size,width,height);
                if(messagePages.Length>1)source=n.Source+"  ·  "+(messagePage+1)+"/"+messagePages.Length;
                Label(g,source,16,2,Ink(accent),new RectangleF(left,y-dy-12,294-left,24),Left);
                MergeLabel(g,outgoingTitle,title,compact?25:22,2,Ink(theme.Text),new RectangleF(left,y-(compact?36:26),width+10,30),Left);
                MergeLabel(g,outgoingBody,messagePages[messagePage],size,1,Detail(theme.Text),
                    new RectangleF(left+9*(1-detail),y+(compact?-3:2)+8*(1-detail),width,height),MessageFormat);
                g.Restore(s);
                return;
            }
            if(song)
            {
                using var bars=new Pen(Ink(accent),3.7f){StartCap=LineCap.Round,EndCap=LineCap.Round};
                for(int i=0;i<4;i++)
                {
                    float amp=2+(i==1?5:i==2?3:1)+levels[i*8]*3;
                    g.DrawLine(bars,left+3+i*6,y-dy-amp,left+3+i*6,y-dy+amp);
                }
            }
            float sourceX=left+(song?30:0);
            Label(g,source,16,2,Ink(accent),new RectangleF(sourceX,y-dy-13,295-sourceX,26),Left);
            float textWidth=376-left;
            float titleY=y+(!tracker && string.IsNullOrEmpty(n.Body)?10:0);
            if(islandTitleSize==0 || compact!=titleWasCompact)
            {
                titleWasCompact=compact;
                islandTitleSize=compact?29:26;
                // Fit once per notification. Keep a legible floor for a long
                // title and leave ellipsis to the single-line text formatter.
                while(islandTitleSize>22 && g.MeasureString(n.Title,Panel.GetFont(islandTitleSize,2),
                    new SizeF(8192,40),Left).Width>textWidth-2)islandTitleSize--;
            }
            Label(g,title,islandTitleSize,2,Ink(theme.Text),new RectangleF(left,titleY-19,textWidth,38),Left);
            float bottom=cy+dy+13*(1-detail)-2*Pulse(detail);
            if(n.Kind==IslandKind.Power)
            {
                string state=n.Minutes<=0?n.Body:n.Glyph=="charge" ? L.T("Pleine vers ","Full by ")+EndLabel(local,n.Minutes) :
                    n.Glyph=="battery" ? n.Body+" · ≈ "+ClockDuration(n.Minutes):n.Body;
                Label(g,n.Battery+" %  ·  "+state,18,2,Detail(accent),new RectangleF(left,bottom-16,textWidth,32),Left);
            }
            else if(n.Kind==IslandKind.Battery)
            {
                string runtime=n.Minutes>0 ? "≈ "+ClockDuration(n.Minutes)+(n.Predictive?L.T(" restantes"," left"):"") : L.T("Batterie faible","Low battery");
                Label(g,n.Battery+" %",22,2,Detail(accent),new RectangleF(left,bottom-16,68,32),Left);
                Label(g,"·  "+runtime,19,1,Detail(theme.Muted),new RectangleF(left+64,bottom-15,textWidth-64,30),Left);
            }
            else Label(g,n.Body,20,1,Detail(tracker?accent:theme.Muted),new RectangleF(left,bottom-16,textWidth,32),Left);
        }
        g.Restore(s);
    }

    private void MergeLabel(Graphics g,string before,string after,int size,int face,Color ink,RectangleF area,StringFormat format)
    {
        if(before==null || before==after){Label(g,after,size,face,ink,area,format);return;}
        var saved=g.Save();
        g.SetClip(area,CombineMode.Intersect);
        float t=Smooth(Unit(islandSwap.Value));
        float height=area.Height*.82f;
        var previous=area;
        previous.Offset(0,-height*t);
        area.Offset(0,height*(1-t));
        if(t<1)Label(g,before,size,face,Color.FromArgb((int)(ink.A*(1-t)),ink),previous,format);
        if(t>0)Label(g,after,size,face,Color.FromArgb((int)(ink.A*t),ink),area,format);
        g.Restore(saved);
    }

    private void DrawBurstCount(Graphics g,int count,float x,float y,Color accent,float alpha)
    {
        string text=count>99?"99+":count.ToString(CultureInfo.InvariantCulture);
        float scale=(.8f+.2f*alpha)*(1+.12f*Pulse(Unit(islandSwap.Value)));
        float width=(text.Length==1?32:text.Length==2?38:46)*scale;
        float height=30*scale;
        var bounds=new RectangleF(x-width/2,y-height/2,width,height);
        using var pill=Panel.RoundPath(bounds,height/2);
        using var paint=new SolidBrush(Color.FromArgb((int)(255*alpha),accent));
        using var rim=new Pen(Color.Black,6);
        g.DrawPath(rim,pill);
        g.FillPath(paint,pill);
        Label(g,text,17,2,Color.Black,bounds,Center);
    }

    private void DrawMiniBars(Graphics g,ExpressiveTheme theme,float alpha)
    {
        using var pen=new Pen(Color.FromArgb((int)(255*alpha),theme.Alternate),5.4f)
            {StartCap=LineCap.Round,EndCap=LineCap.Round};
        for(int i=0;i<5;i++)
        {
            float height=Settings.Visual==WatchVisual.Off ? 2 : 1.8f+(.22f+levels[4*i])*(i==2?15:i%2==1?10:4);
            g.DrawLine(pen,287+i*8,320-height,287+i*8,320+height);
        }
    }
}
