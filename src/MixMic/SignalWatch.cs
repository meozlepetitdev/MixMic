using System;
using System.Drawing;
using System.Diagnostics;

namespace MixMic;

internal sealed partial class WristView
{
    internal SignalLocal SignalPeople;
    SignalLocal.Entry[] reportRows;
    SignalLocal.Entry reportSelection;
    bool reportStale,reportReady;
    int reportRevision,reportPage;
    string reportResult="";
    bool CanOpenReports=>Settings.SignalAlerts && SignalPeople!=null && !Settings.Streamer;
    static readonly Rectangle ReportsPrev=new(24,518,86,78),ReportsNext=new(306,518,86,78),
        ReportsRefresh=new(116,518,184,78),ReportsConfirm=new(24,508,368,85);
    static Rectangle ReportBox(int i)=>new(24,166+i*110,368,103);

    void CloseReports()
    {
        if(reportRows==null)return;
        reportRows=null;reportSelection=null;reportResult="";reportStale=false;
        hasImage=false;
    }
    void OpenReports()
    {
        // Freeze the displayed rows until the user refreshes. A new arrival
        // must never move a different person under an already pressed pointer.
        reportRevision=SignalPeople.Revision;
        reportRows=SignalPeople.Entries(1);
        reportSelection=null;reportPage=0;reportStale=false;reportResult="";
        MoveContent();hasImage=false;
    }
    string ReportAt(Point p)
    {
        if(HeaderAction.Contains(p))return "back";
        if(!CanOpenReports)return "";
        if(reportSelection!=null)return reportResult=="" && ReportsConfirm.Contains(p)?"report-open":"";
        if(ReportsRefresh.Contains(p))return "report-refresh";
        if(reportPage>0 && ReportsPrev.Contains(p))return "report-prev";
        if((reportPage+1)*3<reportRows.Length && ReportsNext.Contains(p))return "report-next";
        for(int i=0;i<3 && i+reportPage*3<reportRows.Length;i++)
            if(ReportBox(i).Contains(p))return "report-"+i;
        return "";
    }
    void ClickReport(string id)
    {
        hasImage=false;
        if(!CanOpenReports){CloseReports();return;}
        if(id=="back")
        {
            if(reportSelection!=null){reportSelection=null;reportResult="";}
            else CloseReports();
            MoveContent();return;
        }
        if(reportSelection!=null)
        {
            if(id!="report-open" || reportResult!="")return;
            if(!SignalPeople.CanReport(reportSelection)){reportResult=L.T("Actualise la liste","Refresh the list");return;}
            string url=SignalLocal.ReportUrl(reportSelection.Id);
            if(url==null)return;
            try
            {
                Process.Start(new ProcessStartInfo(url){UseShellExecute=true})?.Dispose();
                reportResult=L.T("À compléter sur PC","Finish on PC");
            }
            catch(Exception){reportResult=L.T("Navigateur indisponible","Browser unavailable");}
            return;
        }
        if(id=="report-refresh"){OpenReports();return;}
        if(id=="report-next" && (reportPage+1)*3<reportRows.Length)reportPage++;
        if(id=="report-prev" && reportPage>0)reportPage--;
        for(int i=0;i<3 && i+reportPage*3<reportRows.Length;i++)
            if(id=="report-"+i)reportSelection=reportRows[reportPage*3+i];
        MoveContent();
    }
    void DrawReports(Graphics g,ExpressiveTheme t,float press)
    {
        DrawPageTitle(g,t,null,"Signal VR",false,press);
        void Action(Rectangle box,string id,string text,bool active,bool primary=false)
        {
            Color fg=active?(primary?t.OnAccent:t.Text):t.Muted;
            ButtonShape(g,box,id,active&&primary?t.Accent:t.SurfaceHigh,fg,35,press);
            Label(g,text,22,2,fg,box,Center);
        }
        if(reportSelection!=null)
        {
            var e=reportSelection;
            Fill(g,new RectangleF(24,128,368,152),40,t.SecondaryContainer);
            Label(g,e.Title,27,2,t.Text,new RectangleF(42,148,332,58),Center);
            Label(g,e.When.ToLocalTime().ToString("HH:mm:ss")+e.Identity,20,1,t.Alternate,new RectangleF(42,204,332,46),Center);
            Label(g,L.T("Préremplir le profil VRChat dans ton navigateur ? Tu vérifieras le dossier sur PC avant l’envoi.",
                "Prefill the VRChat profile in your browser? Review the report on your PC before submitting."),
                22,1,t.Text,new RectangleF(42,292,332,194),CenteredWrap);
            Action(ReportsConfirm,"report-open",reportResult!=""?reportResult:L.T("Ouvrir sur PC","Open on PC"),reportResult=="",true);
            return;
        }
        int pages=Math.Max(1,(reportRows.Length+2)/3);
        Label(g,L.T("Arrivées récentes","Recent arrivals")+"  ·  "+(reportPage+1)+"/"+pages,
            20,2,t.Alternate,new RectangleF(26,104,364,54),Center);
        if(reportRows.Length==0)Label(g,L.T("Aucune arrivée détectée dans cette instance.","No arrivals detected in this instance."),
            22,1,t.Muted,new RectangleF(48,221,320,154),CenteredWrap);
        for(int i=0;i<3 && i+reportPage*3<reportRows.Length;i++)
        {
            var e=reportRows[reportPage*3+i];
            var r=ReportBox(i);
            ButtonShape(g,r,"report-"+i,t.SurfaceHigh,t.Text,i==0?35:18,press);
            Label(g,e.Title,23,2,t.Text,new RectangleF(46,r.Y+10,302,43),Left);
            Label(g,e.When.ToLocalTime().ToString("HH:mm:ss")+e.Identity,18,1,t.Muted,new RectangleF(46,r.Y+51,302,35),Left);
            Panel.Glyph(g,"arrow",355,r.Y+51,23,t.Accent);
        }
        Action(ReportsPrev,"report-prev","‹",reportPage>0);
        Action(ReportsRefresh,"report-refresh",L.T("Actualiser","Refresh"),true,reportStale);
        Action(ReportsNext,"report-next","›",reportPage+1<pages);
    }
}
