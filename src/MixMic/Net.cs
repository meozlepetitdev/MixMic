using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Text;
using System.Web.Script.Serialization;

namespace MixMic;

internal static class Net
{
	public const string Home = "https://github.com/meozlepetitdev/MixMic";

	public static readonly string Version;

	public static string Agent => "MixMic v" + Version + " (https://github.com/meozlepetitdev/MixMic)";

	static Net()
	{
		Version = typeof(Net).Assembly.GetName().Version.ToString(3);
		ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
	}

	public static HttpWebRequest Open(string url, int timeoutMs)
	{
		HttpWebRequest httpWebRequest = (HttpWebRequest)WebRequest.Create(url);
		httpWebRequest.UserAgent = Agent;
		httpWebRequest.Timeout = timeoutMs;
		httpWebRequest.ReadWriteTimeout = timeoutMs;
		httpWebRequest.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
		return httpWebRequest;
	}

	public static string Get(string url, string accept, out int status, out int retryAfter, int timeoutMs=8000, int maxChars=int.MaxValue)
	{
		status = 0;
		retryAfter = 0;
		HttpWebRequest httpWebRequest = Open(url, timeoutMs);
		if (accept != null)
		{
			httpWebRequest.Accept = accept;
		}
		try
		{
			using HttpWebResponse httpWebResponse = (HttpWebResponse)httpWebRequest.GetResponse();
			status = (int)httpWebResponse.StatusCode;
			return Read(httpWebResponse,maxChars);
		}
		catch (WebException ex)
		{
			if (!(ex.Response is HttpWebResponse httpWebResponse2))
			{
				return null;
			}
			using (httpWebResponse2)
			{
				status = (int)httpWebResponse2.StatusCode;
				if (int.TryParse(httpWebResponse2.Headers["Retry-After"], out var result))
				{
					retryAfter = Math.Max(1, Math.Min(3600, result));
				}
				try
				{
					return Read(httpWebResponse2,maxChars);
				}
				catch (IOException)
				{
					return null;
				}
			}
		}
	}

	private static string Read(HttpWebResponse w,int limit)
	{
		using Stream stream = w.GetResponseStream();
		using StreamReader streamReader = new StreamReader(stream, Encoding.UTF8);
		if(limit==int.MaxValue)return streamReader.ReadToEnd();
		var data=new StringBuilder();
		var chunk=new char[4096];
		int n;
		while((n=streamReader.Read(chunk,0,chunk.Length))>0)
		{
			if(n>limit-data.Length)throw new InvalidDataException();
			data.Append(chunk,0,n);
		}
		return data.ToString();
	}

	public static object Json(string s)
	{
		JavaScriptSerializer javaScriptSerializer = new JavaScriptSerializer();
		javaScriptSerializer.MaxJsonLength = 16777216;
		return javaScriptSerializer.DeserializeObject(s);
	}

	public static string Str(object o, string key)
	{
		if (!(o is IDictionary<string, object> dictionary) || !dictionary.TryGetValue(key, out var value) || value == null)
		{
			return null;
		}
		return Convert.ToString(value, CultureInfo.InvariantCulture);
	}

	public static double Num(object o, string key)
	{
		if (!(o is IDictionary<string, object> dictionary) || !dictionary.TryGetValue(key, out var value) || value == null)
		{
			return double.NaN;
		}
		try
		{
			return Convert.ToDouble(value, CultureInfo.InvariantCulture);
		}
		catch (FormatException)
		{
			return double.NaN;
		}
		catch (InvalidCastException)
		{
			return double.NaN;
		}
	}

	public static bool Bool(object o, string key)
	{
		if (o is IDictionary<string, object> dictionary && dictionary.TryGetValue(key, out var value) && value is bool)
		{
			return (bool)value;
		}
		return false;
	}
}
