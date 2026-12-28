using System;
using System.IO;
using System.Net;
using System.Net.Security;
using System.Threading;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace CU_ServerPilot;

// ============================================================================
//  VersionCheck - 在线版本检查（v0.26.0）
//  ---------------------------------------------------------------------------
//  启动 5 秒后**后台线程**请求 GitHub Releases API 的最新版本，与当前版本比较。
//
//  为什么不用 UnityWebRequest：
//    ① 它不读 Windows 系统代理设置，Watt Toolkit 的"系统代理模式"对它无效；
//    ② 它用 UnityTLS，不信任 Watt Toolkit 在"Hosts 模式"下签发的自签证书；
//    ③ 它内部可能走 c-ares，连 hosts 文件改写都不一定生效。
//  换成 .NET 的 HttpWebRequest 后，上面三条全部自动满足（系统 DNS 读 hosts、
//  默认走系统代理、证书回调可接管），代价是必须放在后台线程（同步阻塞）。
// ============================================================================

public static class VersionCheck
{
    public const string CurrentVersion = "0.27.29";

    private static readonly string[] Urls =
    {
        "https://api.github.com/repos/STEM-Fish/CU_ServerPilot/releases/latest",
        "https://gh-proxy.com/https://api.github.com/repos/STEM-Fish/CU_ServerPilot/releases/latest",
        "https://ghfast.top/https://api.github.com/repos/STEM-Fish/CU_ServerPilot/releases/latest",
        "https://ghproxy.net/https://api.github.com/repos/STEM-Fish/CU_ServerPilot/releases/latest",
    };

    // ModUI 直接读这两个字段（跨线程读写，用 volatile 保证可见性）
    public static volatile string LatestVersion = "";
    public static volatile bool HasNew;

    private static bool _started;
    private static bool _done;
    private static float _startAt = -1f;

    // 插件 Update 调用
    public static void Update()
    {
        if (_done || _started) return;
        if (_startAt < 0f) { _startAt = Time.time + 5f; return; }   // 启动 5 秒后再查
        if (Time.time < _startAt) return;

        _started = true;
        var t = new Thread(Work) { IsBackground = true, Name = "CUSP-VersionCheck" };
        t.Start();
    }

    // 保留给 Plugin.cs 调用；现在是纯后台线程，不需要轮询
    public static void Poll() { }

    private static void Work()
    {
        RemoteCertificateValidationCallback oldCb = null;
        try
        {
            try { ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12; } catch { }

            // Hosts 加速模式下 github 域名指向 127.0.0.1，证书由 Watt Toolkit 自签，
            // 系统信任链里不一定有它。这里只读公开的 release 元数据，放行即可。
            oldCb = ServicePointManager.ServerCertificateValidationCallback;
            ServicePointManager.ServerCertificateValidationCallback =
                (sender, certificate, chain, errors) => true;

            for (int i = 0; i < Urls.Length; i++)
            {
                string tag = null;
                try
                {
                    var req = (HttpWebRequest)WebRequest.Create(Urls[i]);
                    req.UserAgent = "CU_ServerPilot/" + CurrentVersion;
                    req.Accept = "application/vnd.github+json";
                    req.Timeout = 8000;
                    req.ReadWriteTimeout = 8000;
                    req.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;

                    using (var resp = (HttpWebResponse)req.GetResponse())
                    using (var sr = new StreamReader(resp.GetResponseStream()))
                    {
                        var json = JObject.Parse(sr.ReadToEnd());
                        tag = (string)json["tag_name"];
                    }
                }
                catch (Exception e)
                {
                    Plugin.Log.LogWarning($"[CU_ServerPilot] 版本检查源 {i + 1} 失败：" +
                                          $"{e.GetType().Name}: {e.Message}");
                }

                if (string.IsNullOrEmpty(tag)) continue;

                LatestVersion = tag.TrimStart('v', 'V');
                HasNew = IsNewer(LatestVersion, CurrentVersion);
                Plugin.Log.LogInfo($"[CU_ServerPilot] 版本检查（源 {i + 1}）: 当前 v{CurrentVersion}, " +
                                   $"最新 v{LatestVersion}, {(HasNew ? "发现新版本" : "已是最新")}");
                return;
            }

            Plugin.Log.LogInfo("[CU_ServerPilot] 版本检查：所有源均不可用（不影响游戏）");
        }
        catch (Exception e)
        {
            Plugin.Log.LogWarning($"[CU_ServerPilot] 版本检查线程异常: {e.Message}");
        }
        finally
        {
            try { ServicePointManager.ServerCertificateValidationCallback = oldCb; } catch { }
            _done = true;
        }
    }

    // 语义化版本比较：a > b → true
    private static bool IsNewer(string a, string b)
    {
        try
        {
            var pa = Parse(a);
            var pb = Parse(b);
            for (int i = 0; i < 3; i++)
            {
                if (pa[i] != pb[i]) return pa[i] > pb[i];
            }
            return false;
        }
        catch { return false; }
    }

    private static int[] Parse(string v)
    {
        var parts = v.Split('.');
        var r = new int[3];
        for (int i = 0; i < 3; i++)
        {
            int n = 0;
            if (i < parts.Length) int.TryParse(parts[i], out n);
            r[i] = n;
        }
        return r;
    }
}
