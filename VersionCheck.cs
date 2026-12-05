using System;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.Networking;

namespace CU_ServerPilot;

// ============================================================================
//  VersionCheck - 在线版本检查（v0.10.7）
//  ---------------------------------------------------------------------------
//  启动 5 秒后异步请求 GitHub Releases API 的最新版本，与当前版本比较。
//  有新版本时 ModUI 显示提示。网络不可用/超时/解析失败全部静默（不影响游戏）。
// ============================================================================

public static class VersionCheck
{
    public const string CurrentVersion = "0.10.8";
    // ★ GitHub API 在国内经常连不上（DNS 污染 / 握手被重置），单一 URL 等于更新器永远失效。
    //   这里按顺序试：官方 → 几个常用反代。第一个成功就停，全失败就静默（不影响游戏）。
    private static readonly string[] Urls =
    {
        "https://api.github.com/repos/STEM-Fish/CU_ServerPilot/releases/latest",
        "https://gh-proxy.com/https://api.github.com/repos/STEM-Fish/CU_ServerPilot/releases/latest",
        "https://ghfast.top/https://api.github.com/repos/STEM-Fish/CU_ServerPilot/releases/latest",
        "https://ghproxy.net/https://api.github.com/repos/STEM-Fish/CU_ServerPilot/releases/latest",
    };

    public static string LatestVersion = "";
    public static bool HasNew { get; private set; }

    private static bool _started;
    private static bool _done;
    private static int _urlIdx;
    private static float _startAt = -1f;
    private static UnityWebRequest _req;

    // 插件 Update 调用
    public static void Update()
    {
        if (_done || _req != null) return;
        if (_startAt < 0f) { _startAt = Time.time + 5f; return; }   // 启动 5 秒后再查
        if (Time.time < _startAt) return;

        _started = true;
        StartNext();
    }

    private static void StartNext()
    {
        while (_urlIdx < Urls.Length)
        {
            try
            {
                _req = UnityWebRequest.Get(Urls[_urlIdx]);
                _req.timeout = 6;
                _req.SendWebRequest();
                return;
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning($"[CU_ServerPilot] 版本检查源 {_urlIdx + 1} 启动失败: {e.Message}");
                _urlIdx++;
            }
        }

        _done = true;
        Plugin.Log.LogInfo("[CU_ServerPilot] 版本检查：所有源均不可用（不影响游戏）");
    }

    // 插件 Update 调用：检查请求是否完成
    public static void Poll()
    {
        if (_req == null) return;
        if (!_req.isDone) return;

        bool ok = false;
        try
        {
            ok = _req.result == UnityWebRequest.Result.Success;
            if (ok)
            {
                var json = JObject.Parse(_req.downloadHandler.text);
                string tag = (string)json["tag_name"];
                if (!string.IsNullOrEmpty(tag))
                {
                    LatestVersion = tag.TrimStart('v', 'V');
                    HasNew = IsNewer(LatestVersion, CurrentVersion);
                    Plugin.Log.LogInfo($"[CU_ServerPilot] 版本检查（源 {_urlIdx + 1}）: 当前 v{CurrentVersion}, " +
                                       $"最新 v{LatestVersion}, {(HasNew ? "发现新版本" : "已是最新")}");
                    _done = true;
                }
                else
                {
                    ok = false;      // 解析不出 tag 也当作这个源失败
                }
            }
        }
        catch (Exception e)
        {
            Plugin.Log.LogWarning($"[CU_ServerPilot] 版本检查解析失败: {e.Message}");
            ok = false;
        }
        finally
        {
            try { _req.Dispose(); } catch { }
            _req = null;
        }

        if (ok) return;

        _urlIdx++;
        if (_urlIdx < Urls.Length) StartNext();
        else
        {
            _done = true;
            Plugin.Log.LogInfo("[CU_ServerPilot] 版本检查：所有源均不可用（不影响游戏）");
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
