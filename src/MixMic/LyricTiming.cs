using System;
using System.Collections.Generic;
using System.Globalization;

namespace MixMic;

// Visual pacing for line-only LRC. Never change the actual line boundaries.
// Build once per track, off the paint path. Timed spans always take precedence.
internal static class LyricTiming
{
    internal static LyricLine[] Prepare(LyricLine[] lines)
    {
        int budget=16384;
        for(int i=0;i<lines.Length && budget>0;i++)
        {
            var line=lines[i];
            if(line.Words.Length!=0 || string.IsNullOrWhiteSpace(line.Text) || line.Text.Length>512)continue;
            double next=i+1<lines.Length ? lines[i+1].Time : double.PositiveInfinity;
            if(line.End>line.Time)next=Math.Min(next,line.End);
            if(next-line.Time<.24)continue;
            var parts=new List<LyricWord>();
            var s=line.Text;
            var elements=StringInfo.GetTextElementEnumerator(s);
            int start=-1, size=0;
            double weight=0;
            void Finish(int end)
            {
                if(start<0)return;
                double pause=".,;:!?…，。！？".IndexOf(s[end-1])>=0?.6:0;
                parts.Add(new LyricWord{Start=start,Length=end-start,Time=weight});
                weight+=.65+Math.Sqrt(size)+pause;
                size=0;start=-1;
            }
            while(elements.MoveNext())
            {
                int pos=elements.ElementIndex;
                char ch=s[pos];
                if(char.IsWhiteSpace(ch)){Finish(pos);continue;}
                bool separate=ch>='\u3040' && ch<='\u30ff' || ch>='\u3400' && ch<='\u9fff' ||
                              ch>='\uac00' && ch<='\ud7af';
                if(separate)Finish(pos);
                if(start<0)start=pos;
                size++;
            }
            Finish(s.Length);
            if(parts.Count==0 || parts.Count>128 || parts.Count>budget)continue;
            double span=Math.Min((next-line.Time)*.94,Math.Min(10,Math.Max(1.05,weight*.33)));
            if(double.IsInfinity(next))span=Math.Min(5.5,Math.Max(.9,weight*.19));
            var words=parts.ToArray();
            for(int j=0;j<words.Length;j++)
            {
                words[j].Time=line.Time+span*words[j].Time/weight;
                words[j].End=line.Time+span*(j+1<words.Length?words[j+1].Time/weight:1);
            }
            line.Estimated=true;
            line.Words=words;
            budget-=words.Length;
        }
        return lines;
    }
}
