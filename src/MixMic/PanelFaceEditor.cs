using System;
using System.Drawing;

namespace MixMic;

internal sealed partial class Panel
{
    private static readonly Rectangle FaceBounds=new Rectangle(62,205,259,398);
    private static readonly RectangleF LeftSlot=MapSlot(WristView.LeftWidget);
    private static readonly RectangleF RightSlot=MapSlot(WristView.RightWidget);
    private static readonly RectangleF LeftChoice=new RectangleF(911,419,154,44);
    private static readonly RectangleF RightChoice=new RectangleF(1070,419,155,44);
    private Point widgetOrigin;
    private bool draggingWidget,editRight;

    private static RectangleF MapSlot(Rectangle slot)
    {
        float sx=FaceBounds.Width/(float)WristView.W;
        float sy=FaceBounds.Height/(float)WristView.H;
        return new RectangleF(FaceBounds.Left+slot.X*sx,FaceBounds.Top+slot.Y*sy,
            slot.Width*sx,slot.Height*sy);
    }

    private bool? WidgetDropSide(Point point)
    {
        if(page!=WatchTab || settingsPage!=5 || Settings.Layout.Lyrics)return null;
        if(LeftSlot.Contains(point) || LeftChoice.Contains(point))return false;
        if(RightSlot.Contains(point) || RightChoice.Contains(point))return true;
        return null;
    }

    private void PlaceWidget(WatchWidget widget,bool right)
    {
        editRight=right;
        var layout=Settings.Layout;
        if((right?layout.Right:layout.Left)==widget)return;
        // Choose swaps occupied slots. Hover and cancelled drags never reach settings.
        layout.Choose(!right,widget);
        Settings.Save(engine);
    }

    private void DrawWidgetEditor(WatchLayout layout)
    {
        bool? over=pointerInside?WidgetDropSide(pointer):null;
        for(int i=0;i<2;i++)
        {
            bool right=i==1;
            var slot=right?RightSlot:LeftSlot;
            string id=right?"slot-right":"slot-left";
            Add(id,slot,()=>editRight=right,false).Widget=right?layout.Right:layout.Left;
            bool active=draggingWidget?over==right:editRight==right;
            if(active || draggingWidget || hover==id || focus==id)
            {
                var tint=active?Theme.Accent:focus==id?Theme.Focus:Theme.Muted;
                if(active && draggingWidget)Card(slot,Color.FromArgb(70,tint),14);
                MaterialPaint.Stroke(g,RectangleF.Inflate(slot,1,1),14,tint,active?3:1.5f);
            }
            Button(right?"choose-right":"choose-left",right?RightChoice:LeftChoice,
                right?L.T("Droite","Right"):L.T("Gauche","Left"),()=>editRight=right,
                selected:active,joinLeft:right,joinRight:!right,restRadius:22,persist:false);
        }
        for(int i=0;i<4;i++)
        {
            var widget=(WatchWidget)i;
            bool selected=(editRight?layout.Right:layout.Left)==widget;
            var box=new RectangleF(390+210*i,352,205,56);
            Button("face-widget-"+i,box,WatchLayout.Name(widget),()=>PlaceWidget(widget,editRight),
                selected:selected,restRadius:19,persist:false);
            targets[targets.Count-1].Widget=widget;
            var tint=selected?Theme.OnAccent:Theme.OnSecondaryContainer;
            for(int col=0;col<2;col++)
                for(int row=0;row<3;row++)
                    Card(new RectangleF(box.X+15+col*6,box.Y+20+row*6,3,3),tint,1.5f);
        }
        Text(draggingWidget?L.T("Dépose sur une tuile. Échap pour annuler.","Drop on a tile. Press Esc to cancel."):
            L.T("Glisse sur l’aperçu ou choisis un côté puis un widget.","Drag onto the preview or pick a side, then a widget."),
            new RectangleF(397,418,508,46),17,Theme.Muted);
    }

    private void DrawWidgetGhost(WatchWidget widget)
    {
        var box=new RectangleF(Math.Max(8,Math.Min(1100,pointer.X-85)),Math.Max(8,pointer.Y-64),170,44);
        Card(new RectangleF(box.X,box.Y+4,box.Width,box.Height),Color.FromArgb(80,Color.Black),22);
        Card(box,Theme.Accent,22);
        Text(WatchLayout.Name(widget),box,17,Theme.OnAccent,true,StringAlignment.Center);
    }
}
