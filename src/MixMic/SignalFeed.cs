using System;
using System.IO;
using System.Net;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Web.Script.Serialization;

namespace MixMic;

// Immutable after parsing. Lookups never generate network traffic.
internal sealed class SignalList
{
    const string PublicModulus="yOWRkInWHasSAmwio+az+mb5wbTPQ3uQqrBAxGC/O0x3RS0TadtPO6K99lrQ+28uFdjRRWE2dp0TdxUyFsedJkUenaGzCw13jU2UASJDpGbWGnNX2+rueVweikiDZCky0R5ARtrKWSZxR7OTIzvCeY94oOGn82nxbQpLEb7ei0zfeYSIcKAJVb72dsGPqSYfUZVl1vpSKkrP5WufWXQq2RbSdfKGpcDYHUl8rPT4paf9A99Ful6Qo3itrfU3C83JOsK70d2anwXeApy/a3etx2bLY+pc8sGSnV0DXOjaJcUFmv2ej2/LkxgNAG1ELWhyYifJQrEkXMxp0sNWvxqeGnRhNLV4yU/w3C8dplCv8qSxK/XgeAsT7TQWkOC0aZ70LjwCrZFoqiau9lgPB2u/xfC+ftQAFJrhtEYGXItYW94DIJ1G8VTR6aJvjAZzaQ5XhsVNMvTzE2WYgcgyj2/AEiTBCGm2mrr49rpXkoISa5Xe85kz742JLvtyW7Xbutm3";
    internal const int Limit=2097152;
    internal readonly long Issued,Expires;
    readonly Dictionary<string,long> alerts=new(StringComparer.Ordinal);
    SignalList(long issued,long expires){Issued=issued;Expires=expires;}
    internal static string Hash(string id)
    {
        if(!IsId(id))return null;
        using var sha=SHA256.Create();
        return BitConverter.ToString(sha.ComputeHash(Encoding.ASCII.GetBytes(id.ToLowerInvariant())))
            .Replace("-","").ToLowerInvariant();
    }
    internal static bool IsId(string id)=>id!=null && id.Length==40 && id.StartsWith("usr_",StringComparison.Ordinal) &&
        Guid.TryParseExact(id.Substring(4),"D",out var guid) && guid!=Guid.Empty;
    internal bool Contains(string id,long now)
    {
        if(now>=Expires || Issued>now+300 || alerts.Count==0)return false;
        string hash=Hash(id);
        return hash!=null && alerts.TryGetValue(hash,out long until) && now<until;
    }
    internal static SignalList Parse(byte[] bytes,long now,long floor=0,string modulus=PublicModulus)
    {
        if(bytes.Length>Limit)throw new InvalidDataException();
        var json=new JavaScriptSerializer{MaxJsonLength=Limit,RecursionLimit=6};
        var utf=new UTF8Encoding(false,true);
        var envelope=(Dictionary<string,object>)json.DeserializeObject(utf.GetString(bytes));
        byte[] raw=Convert.FromBase64String((string)envelope["payload"]);
        byte[] signature=Convert.FromBase64String((string)envelope["signature"]);
        if(raw.Length>1310720 || signature.Length!=384)throw new InvalidDataException();
        using(var rsa=RSA.Create())
        {
            rsa.ImportParameters(new RSAParameters{Modulus=Convert.FromBase64String(modulus),Exponent=new byte[]{1,0,1}});
            if(!rsa.VerifyData(raw,signature,HashAlgorithmName.SHA256,RSASignaturePadding.Pkcs1))throw new InvalidDataException();
        }
        var doc=(Dictionary<string,object>)json.DeserializeObject(utf.GetString(raw));
        long issued=Convert.ToInt64(doc["issued"]),expires=Convert.ToInt64(doc["expires"]);
        var rows=(object[])doc["alerts"];
        if((int)doc["version"]!=1 || issued<floor || issued>now+300 || expires<=now ||
           expires<=issued || expires>issued+172800 || rows.Length>10000)throw new InvalidDataException();
        var list=new SignalList(issued,expires);
        foreach(Dictionary<string,object> row in rows)
        {
            string hash=(string)row["hash"];
            long until=Convert.ToInt64(row["until"]);
            if(hash.Length!=64 || until>issued+604800)throw new InvalidDataException();
            if(until>now)list.alerts.Add(hash,until);
        }
        return list;
    }
}

internal sealed class SignalFeed
{
    internal static readonly string Origin="https://signal-vr.tail893a7a.ts.net";
    static long Now=>DateTimeOffset.UtcNow.ToUnixTimeSeconds();
    volatile SignalList current;
    internal SignalList Current=>current;
    volatile bool failed;
    long next,manualAfter;
    int busy;
    int failures;
    internal bool Checking=>Volatile.Read(ref busy)!=0;
    internal bool CanRefresh=>Settings.SignalAlerts && !Checking && Now>=Interlocked.Read(ref manualAfter);
    internal int Cooldown=>Settings.SignalAlerts?(int)Math.Min(60,Math.Max(0,Interlocked.Read(ref manualAfter)-Now)):0;
    string etag;
    readonly Random random=new Random();
    internal bool Match(string id)=>Settings.SignalAlerts && !SignalLocal.Trusted(id) && current?.Contains(id,Now)==true;
    internal string Status
    {
        get
        {
            if(Origin=="")return L.T("Service non configuré","Service not configured");
            if(!Settings.SignalAlerts)return L.T("Désactivé","Off");
            if(Checking)return L.T("Vérification…","Checking…");
            var list=current;
            if(list==null || list.Expires<=Now)return failed?L.T("Flux indisponible","Feed unavailable"):L.T("Vérification…","Checking…");
            return (failed?L.T("Échec de synchro · cache valide","Sync failed · cached list"):L.T("Liste vérifiée","Verified list"))+" · "+
                DateTimeOffset.FromUnixTimeSeconds(list.Issued).LocalDateTime.ToString("dd/MM HH:mm");
        }
    }
    internal void Update(bool manual=false)
    {
        if(!Settings.SignalAlerts || Origin=="" || (manual?!CanRefresh:Now<Interlocked.Read(ref next)) ||
           Interlocked.CompareExchange(ref busy,1,0)!=0)return;
        if(manual)Interlocked.Exchange(ref manualAfter,Now+60);
        _=Task.Run(()=>{
            try
            {
                Refresh(manual);
                failures=0;
                if(manual || Interlocked.Read(ref next)<=Now)
                    Interlocked.Exchange(ref next,Now+3600+random.Next(301));
            }
            catch(Exception)
            {
                failed=true;
                failures=Math.Min(4,failures+1);
                int delay=failures==1?300:failures==2?900:failures==3?1800:3600;
                Interlocked.Exchange(ref next,Now+delay+random.Next(61));
            }
            finally{Interlocked.Exchange(ref busy,0);}
        });
    }
    void Refresh(bool manual)
    {
        var path=Path.Combine(Settings.Dir,"signal-v1.json");
        if(current==null && File.Exists(path) && new FileInfo(path).Length<=SignalList.Limit)
        {
            try{
                var bytes=File.ReadAllBytes(path);
                current=SignalList.Parse(bytes,Now);
                using var sha=SHA256.Create();
                etag="\""+BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-","").ToLowerInvariant()+"\"";
                var age=DateTime.UtcNow-File.GetLastWriteTimeUtc(path);
                if(!manual && age.TotalSeconds>=0 && age.TotalSeconds<3600 && current.Expires>Now+3900)
                {
                    Interlocked.Exchange(ref next,Now+3600-(long)age.TotalSeconds+random.Next(301));
                    return;
                }
            }catch(Exception){}
        }
        if(!Settings.SignalAlerts)return;
        var req=Net.Open(Origin+"/v1/alerts.json",12000);
        req.AllowAutoRedirect=false;
        req.CachePolicy=new System.Net.Cache.RequestCachePolicy(System.Net.Cache.RequestCacheLevel.NoCacheNoStore);
        req.Accept="application/json";
        if(etag!=null && current?.Expires>Now)req.Headers[HttpRequestHeader.IfNoneMatch]=etag;
        try
        {
            using var response=(HttpWebResponse)req.GetResponse();
            // HttpWebRequest can deliver 304 directly when redirects are disabled.
            if(response.StatusCode==HttpStatusCode.NotModified){ConfirmCached(path);return;}
            if(response.StatusCode!=HttpStatusCode.OK || response.ContentLength>SignalList.Limit)throw new InvalidDataException();
            using var input=response.GetResponseStream();
            using var output=new MemoryStream();
            var buffer=new byte[16384];
            int n;
            while((n=input.Read(buffer,0,buffer.Length))>0)
            {
                if(output.Length+n>SignalList.Limit)throw new InvalidDataException();
                output.Write(buffer,0,n);
            }
            var data=output.ToArray();
            var verified=SignalList.Parse(data,Now,current?.Issued??0);
            Directory.CreateDirectory(Settings.Dir);
            string temp=path+"."+Guid.NewGuid().ToString("N");
            try
            {
                File.WriteAllBytes(temp,data);
                if(File.Exists(path))File.Replace(temp,path,null);else File.Move(temp,path);
            }
            finally{File.Delete(temp);}
            current=verified;
            etag=response.Headers["ETag"];
            failed=false;
        }
        catch(WebException ex)
        {
            using var response=ex.Response as HttpWebResponse;
            if(response?.StatusCode!=HttpStatusCode.NotModified)throw;
            ConfirmCached(path);
        }
    }
    void ConfirmCached(string path)
    {
        if(etag==null || current==null || current.Expires<=Now || current.Issued>Now+300)
            throw new InvalidDataException();
        // Never extend signed validity. Only record when the server confirmed this copy.
        if(File.Exists(path))File.SetLastWriteTimeUtc(path,DateTime.UtcNow);
        else etag=null;
        failed=false;
    }
}
