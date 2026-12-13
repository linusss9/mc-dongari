using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace McDongariLauncher
{
    internal class FileItem
    {
        public string file { get; set; }
        public string url { get; set; }
        public long size { get; set; }
        public string category { get; set; }
        public string name { get; set; }
        public string desc { get; set; }
        public List<string> keys { get; set; }
        public List<string> guide { get; set; }
    }

    internal class PatchNoteEntry
    {
        public string version { get; set; }
        public string date { get; set; }
        public string title { get; set; }
        public List<string> items { get; set; }
    }

    internal class ShaderItem : FileItem
    {
        public string id { get; set; }
        public string label { get; set; }
    }

    internal class ResourcePackOption : FileItem
    {
        public string id { get; set; }
        public string shortLabel { get; set; }
        public string label { get; set; }
        public bool isPbr { get; set; }
    }

    internal class ShaderPatchMeta
    {
        public long origSize { get; set; }
        public long langSize { get; set; }
        public string langSha256 { get; set; }
        public string patchedSha256 { get; set; }
    }

    internal class PackManifest
    {
        public string appName { get; set; }
        public string packVersion { get; set; }
        public string minecraftVersion { get; set; }
        public string fabricLoader { get; set; }
        public string profileId { get; set; }
        public string profileName { get; set; }
        public string gameDirName { get; set; }
        public string serverName { get; set; }
        public string serverAddress { get; set; }
        public string remoteManifestUrl { get; set; }
        public List<PatchNoteEntry> patchNotes { get; set; }
        public List<FileItem> mods { get; set; }
        public List<FileItem> resourcePacks { get; set; }
        public List<ResourcePackOption> optionalResourcePacks { get; set; }
        public FileItem shaderLangPack { get; set; }
        public List<ShaderItem> shaders { get; set; }
    }

    internal class UserSettings
    {
        public string selectedShaderId { get; set; }
        public string selectedTextureId { get; set; }
        public int ramGb { get; set; }
        public string lastSyncedVersion { get; set; }
        public List<string> lastManagedResourcePacks { get; set; }
        public int hudLayoutVersion { get; set; }
        public bool hudXaeroDone { get; set; }
        public bool hudSimpleDone { get; set; }
    }

    internal static class ManifestLoader
    {
        public static PackManifest Load(Action<string> log)
        {
            JavaScriptSerializer ser = new JavaScriptSerializer();
            ser.MaxJsonLength = int.MaxValue;
            PackManifest m = null;

            string exeDir = AppDomain.CurrentDomain.BaseDirectory;
            string localPath = Path.Combine(exeDir, "manifest.json");
            if (File.Exists(localPath))
            {
                string json = File.ReadAllText(localPath, Encoding.UTF8);
                m = ser.Deserialize<PackManifest>(json);
                if (log != null) log("로컬 manifest.json을 불러왔습니다.");
            }
            else
            {
                Assembly asm = Assembly.GetExecutingAssembly();
                using (Stream s = asm.GetManifestResourceStream("manifest.json"))
                {
                    if (s == null) throw new Exception("내장 manifest.json 리소스를 찾을 수 없습니다.");
                    using (StreamReader sr = new StreamReader(s, Encoding.UTF8))
                    {
                        m = ser.Deserialize<PackManifest>(sr.ReadToEnd());
                    }
                }
            }

            if (m != null && !string.IsNullOrEmpty(m.remoteManifestUrl))
            {
                try
                {
                    if (log != null) log("온라인 최신 모드 목록 확인 중...");
                    string sep = m.remoteManifestUrl.Contains("?") ? "&" : "?";
                    string url = m.remoteManifestUrl + sep + "t=" + DateTime.UtcNow.Ticks;
                    using (WebClient wc = CreateClient())
                    {
                        wc.CachePolicy = new System.Net.Cache.RequestCachePolicy(System.Net.Cache.RequestCacheLevel.NoCacheNoStore);
                        string remoteJson = wc.DownloadString(url);
                        PackManifest remote = ser.Deserialize<PackManifest>(remoteJson);
                        if (remote != null && remote.mods != null && remote.mods.Count > 0)
                        {
                            if (string.IsNullOrEmpty(remote.remoteManifestUrl)) remote.remoteManifestUrl = m.remoteManifestUrl;
                            m = remote;
                            if (log != null) log("온라인 최신 목록(v" + m.packVersion + ", 모드 " + m.mods.Count + "개)을 적용했습니다.");
                        }
                    }
                }
                catch (Exception ex)
                {
                    if (log != null) log("[안내] 온라인 목록 확인 건너뜀: " + ex.Message);
                }
            }

            return Normalize(m);
        }

        private static PackManifest Normalize(PackManifest m)
        {
            if (m == null) return null;
            if (m.appName == null) m.appName = "마크동아리";
            if (m.packVersion == null) m.packVersion = "0.0.0";
            if (m.serverAddress == null) m.serverAddress = "";
            if (m.mods == null) m.mods = new List<FileItem>();
            else m.mods.RemoveAll(delegate(FileItem x) { return x == null; });
            if (m.resourcePacks == null) m.resourcePacks = new List<FileItem>();
            else m.resourcePacks.RemoveAll(delegate(FileItem x) { return x == null; });
            if (m.optionalResourcePacks == null) m.optionalResourcePacks = new List<ResourcePackOption>();
            else m.optionalResourcePacks.RemoveAll(delegate(ResourcePackOption x) { return x == null; });
            if (m.shaders == null) m.shaders = new List<ShaderItem>();
            else m.shaders.RemoveAll(delegate(ShaderItem x) { return x == null; });
            if (m.patchNotes == null) m.patchNotes = new List<PatchNoteEntry>();
            else m.patchNotes.RemoveAll(delegate(PatchNoteEntry x) { return x == null; });
            return m;
        }

        public static WebClient CreateClient()
        {
            WebClient wc = new WebClient();
            wc.Encoding = Encoding.UTF8;
            wc.Headers.Add("User-Agent", "McDongariLauncher/1.0");
            return wc;
        }
    }

    internal static class ServersDatHelper
    {
        private class ServerEntry
        {
            public string Name;
            public string Ip;
            public byte AcceptTextures;
        }

        public static void EnsureServer(string serversDatPath, string serverName, string serverIp)
        {
            if (string.IsNullOrEmpty(serverIp)) return;
            List<ServerEntry> list = new List<ServerEntry>();

            if (File.Exists(serversDatPath))
            {
                try { list = ReadServers(serversDatPath); }
                catch
                {
                    try { File.Copy(serversDatPath, serversDatPath + ".bak", true); } catch { }
                    list = new List<ServerEntry>();
                }
            }

            bool updated = false;
            for (int i = 0; i < list.Count; i++)
            {
                if (string.Equals(list[i].Name, serverName, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(list[i].Ip, serverIp, StringComparison.OrdinalIgnoreCase))
                {
                    list[i].Name = serverName;
                    list[i].Ip = serverIp;
                    list[i].AcceptTextures = 1;
                    updated = true;
                    break;
                }
            }

            if (!updated)
            {
                ServerEntry se = new ServerEntry();
                se.Name = serverName;
                se.Ip = serverIp;
                se.AcceptTextures = 1;
                list.Insert(0, se);
            }

            WriteServers(serversDatPath, list);
        }

        private static List<ServerEntry> ReadServers(string path)
        {
            List<ServerEntry> result = new List<ServerEntry>();
            byte[] data = File.ReadAllBytes(path);
            using (MemoryStream ms = new MemoryStream(data))
            {
                if (ms.ReadByte() != 10) return result;
                ReadNbtString(ms);
                while (true)
                {
                    int tag = ms.ReadByte();
                    if (tag <= 0) break;
                    string name = ReadNbtString(ms);
                    if (tag == 9 && name == "servers")
                    {
                        int elemType = ms.ReadByte();
                        int count = ReadIntBE(ms);
                        if (elemType == 10)
                        {
                            for (int i = 0; i < count; i++)
                            {
                                ServerEntry se = new ServerEntry();
                                se.AcceptTextures = 1;
                                while (true)
                                {
                                    int subTag = ms.ReadByte();
                                    if (subTag <= 0) break;
                                    string subName = ReadNbtString(ms);
                                    if (subTag == 8)
                                    {
                                        string val = ReadNbtString(ms);
                                        if (subName == "name") se.Name = val;
                                        else if (subName == "ip") se.Ip = val;
                                    }
                                    else if (subTag == 1)
                                    {
                                        byte bv = (byte)ms.ReadByte();
                                        if (subName == "acceptTextures") se.AcceptTextures = bv;
                                    }
                                    else SkipPayload(ms, subTag);
                                }
                                if (!string.IsNullOrEmpty(se.Ip))
                                {
                                    if (string.IsNullOrEmpty(se.Name)) se.Name = se.Ip;
                                    result.Add(se);
                                }
                            }
                        }
                        else for (int i = 0; i < count; i++) SkipPayload(ms, elemType);
                    }
                    else SkipPayload(ms, tag);
                }
            }
            return result;
        }

        private static void SkipPayload(Stream s, int tag)
        {
            switch (tag)
            {
                case 1: s.Position += 1; break;
                case 2: s.Position += 2; break;
                case 3: s.Position += 4; break;
                case 4: s.Position += 8; break;
                case 5: s.Position += 4; break;
                case 6: s.Position += 8; break;
                case 7: s.Position += ReadIntBE(s); break;
                case 8: ReadNbtString(s); break;
                case 9:
                    int et = s.ReadByte();
                    int cnt = ReadIntBE(s);
                    for (int i = 0; i < cnt; i++) SkipPayload(s, et);
                    break;
                case 10:
                    while (true)
                    {
                        int t = s.ReadByte();
                        if (t <= 0) break;
                        ReadNbtString(s);
                        SkipPayload(s, t);
                    }
                    break;
                case 11: s.Position += ReadIntBE(s) * 4; break;
                case 12: s.Position += ReadIntBE(s) * 8; break;
            }
        }

        private static void WriteServers(string path, List<ServerEntry> list)
        {
            using (MemoryStream ms = new MemoryStream())
            {
                ms.WriteByte(10); WriteNbtString(ms, "");
                ms.WriteByte(9); WriteNbtString(ms, "servers");
                ms.WriteByte(10); WriteIntBE(ms, list.Count);
                foreach (ServerEntry se in list)
                {
                    ms.WriteByte(8); WriteNbtString(ms, "name"); WriteNbtString(ms, se.Name);
                    ms.WriteByte(8); WriteNbtString(ms, "ip"); WriteNbtString(ms, se.Ip);
                    ms.WriteByte(1); WriteNbtString(ms, "acceptTextures"); ms.WriteByte(se.AcceptTextures);
                    ms.WriteByte(0);
                }
                ms.WriteByte(0);
                File.WriteAllBytes(path, ms.ToArray());
            }
        }

        private static string ReadNbtString(Stream s)
        {
            int len = (s.ReadByte() << 8) | s.ReadByte();
            byte[] buf = new byte[len];
            s.Read(buf, 0, len);
            return Encoding.UTF8.GetString(buf);
        }

        private static void WriteNbtString(Stream s, string val)
        {
            byte[] buf = Encoding.UTF8.GetBytes(val ?? "");
            s.WriteByte((byte)((buf.Length >> 8) & 0xFF));
            s.WriteByte((byte)(buf.Length & 0xFF));
            s.Write(buf, 0, buf.Length);
        }

        private static int ReadIntBE(Stream s)
        {
            return (s.ReadByte() << 24) | (s.ReadByte() << 16) | (s.ReadByte() << 8) | s.ReadByte();
        }

        private static void WriteIntBE(Stream s, int v)
        {
            s.WriteByte((byte)((v >> 24) & 0xFF));
            s.WriteByte((byte)((v >> 16) & 0xFF));
            s.WriteByte((byte)((v >> 8) & 0xFF));
            s.WriteByte((byte)(v & 0xFF));
        }
    }

    internal static class SyncEngine
    {
        public static string GetMcDir()
        {
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), ".minecraft");
        }

        public static string GetGameDir(PackManifest m)
        {
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), m.gameDirName);
        }

        public static UserSettings LoadUserSettings(PackManifest m)
        {
            UserSettings us = new UserSettings();
            us.selectedShaderId = (m.shaders != null && m.shaders.Count > 0) ? m.shaders[0].id : "off";
            us.selectedTextureId = "default";
            us.ramGb = 6;
            try
            {
                string path = Path.Combine(GetGameDir(m), "dongari-settings.json");
                if (File.Exists(path))
                {
                    JavaScriptSerializer ser = new JavaScriptSerializer();
                    UserSettings loaded = ser.Deserialize<UserSettings>(File.ReadAllText(path, Encoding.UTF8));
                    if (loaded != null)
                    {
                        if (!string.IsNullOrEmpty(loaded.selectedShaderId)) us.selectedShaderId = loaded.selectedShaderId;
                        if (!string.IsNullOrEmpty(loaded.selectedTextureId)) us.selectedTextureId = loaded.selectedTextureId;
                        if (loaded.ramGb >= 2 && loaded.ramGb <= 32) us.ramGb = loaded.ramGb;
                        us.lastSyncedVersion = loaded.lastSyncedVersion;
                        if (loaded.lastManagedResourcePacks != null) us.lastManagedResourcePacks = loaded.lastManagedResourcePacks;
                        us.hudLayoutVersion = loaded.hudLayoutVersion;
                        us.hudXaeroDone = loaded.hudXaeroDone || (loaded.hudLayoutVersion >= 1);
                        us.hudSimpleDone = loaded.hudSimpleDone || (loaded.hudLayoutVersion >= 1);
                    }
                }
            }
            catch { }
            return us;
        }

        private static void ReplaceFileAtomically(string tmpPath, string destPath)
        {
            if (File.Exists(destPath))
                File.Replace(tmpPath, destPath, null, true);
            else
                File.Move(tmpPath, destPath);
        }

        private static string ComputeSha256(string path)
        {
            using (FileStream fs = File.OpenRead(path))
            using (SHA256 sha = SHA256.Create())
            {
                byte[] hash = sha.ComputeHash(fs);
                StringBuilder sb = new StringBuilder(hash.Length * 2);
                for (int i = 0; i < hash.Length; i++) sb.Append(hash[i].ToString("x2"));
                return sb.ToString();
            }
        }

        public static void SaveUserSettings(PackManifest m, UserSettings us, Action<string> log)
        {
            try
            {
                string gameDir = GetGameDir(m);
                Directory.CreateDirectory(gameDir);
                string path = Path.Combine(gameDir, "dongari-settings.json");
                string tmp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
                JavaScriptSerializer ser = new JavaScriptSerializer();
                File.WriteAllText(tmp, ser.Serialize(us), new UTF8Encoding(false));
                ReplaceFileAtomically(tmp, path);
            }
            catch (Exception ex)
            {
                if (log != null) log("[경고] 사용자 설정 저장 실패: " + ex.Message);
            }
        }

        public static bool IsOfficialLauncherRunning()
        {
            string[] names = new string[] { "Minecraft", "MinecraftLauncher" };
            foreach (string n in names)
            {
                try { if (Process.GetProcessesByName(n).Length > 0) return true; } catch { }
            }
            return false;
        }

        public static void RunSync(PackManifest m, string selectedShaderId, string selectedTextureId, int ramGb, Action<string> log, Action<int, int, string> onProgress)
        {
            string mcDir = GetMcDir();
            string gameDir = GetGameDir(m);
            string versionId = string.Format("fabric-loader-{0}-{1}", m.fabricLoader, m.minecraftVersion);
            string verDir = Path.Combine(mcDir, Path.Combine("versions", versionId));
            string modsDir = Path.Combine(gameDir, "mods");
            string rpDir = Path.Combine(gameDir, "resourcepacks");
            string shaderDir = Path.Combine(gameDir, "shaderpacks");
            string configDir = Path.Combine(gameDir, "config");

            Directory.CreateDirectory(verDir);
            Directory.CreateDirectory(modsDir);
            Directory.CreateDirectory(rpDir);
            Directory.CreateDirectory(shaderDir);
            Directory.CreateDirectory(configDir);

            UserSettings prevSettings = LoadUserSettings(m);
            ResourcePackOption chosenTex = FindOptionalResourcePack(m.optionalResourcePacks, selectedTextureId);

            int totalFiles = (m.mods != null ? m.mods.Count : 0)
                           + (m.resourcePacks != null ? m.resourcePacks.Count : 0)
                           + (chosenTex != null ? 1 : 0)
                           + (m.shaderLangPack != null ? 1 : 0)
                           + (m.shaders != null ? m.shaders.Count : 0);
            int totalSteps = totalFiles + 5;
            int step = 0;

            step++;
            if (onProgress != null) onProgress(step, totalSteps, "Fabric " + m.minecraftVersion + " 프로필 확인 중...");
            string profJsonPath = Path.Combine(verDir, versionId + ".json");
            string profUrl = string.Format("https://meta.fabricmc.net/v2/versions/loader/{0}/{1}/profile/json", m.minecraftVersion, m.fabricLoader);
            using (WebClient wc = ManifestLoader.CreateClient()) { wc.DownloadFile(profUrl, profJsonPath); }
            log("[1/5] Fabric " + m.minecraftVersion + " (" + m.fabricLoader + ") 런처 버전 설정 완료");

            step++;
            if (onProgress != null) onProgress(step, totalSteps, "공식 런처 프로필 등록 중...");
            RegisterOfficialProfile(mcDir, gameDir, m, versionId, ramGb);
            log("[2/5] 공식 런처 프로필 등록 완료: " + m.profileName + " (RAM " + ramGb + "GB)");

            step++;
            if (onProgress != null) onProgress(step, totalSteps, "구버전·중복 모드 정리 중...");
            HashSet<string> expectedMods = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (m.mods != null) { foreach (FileItem fi in m.mods) expectedMods.Add(fi.file); }
            int removed = 0;
            foreach (string existing in Directory.GetFiles(modsDir, "*.jar"))
            {
                string fn = Path.GetFileName(existing);
                if (!expectedMods.Contains(fn))
                {
                    File.Delete(existing);
                    log("  [정리] 구버전/중복 모드 제거: " + fn);
                    removed++;
                }
            }
            log("[3/5] 독립 폴더 격리 및 구버전 정리 완료 (제거 " + removed + "개)");

            int fileIdx = 0;
            if (m.mods != null)
                foreach (FileItem fi in m.mods) { fileIdx++; step++; DownloadIfNeeded(fi, Path.Combine(modsDir, fi.file), fileIdx, totalFiles, step, totalSteps, log, onProgress); }
            if (m.resourcePacks != null)
                foreach (FileItem fi in m.resourcePacks) { fileIdx++; step++; DownloadIfNeeded(fi, Path.Combine(rpDir, fi.file), fileIdx, totalFiles, step, totalSteps, log, onProgress); }
            if (chosenTex != null)
                { fileIdx++; step++; DownloadIfNeeded(chosenTex, Path.Combine(rpDir, chosenTex.file), fileIdx, totalFiles, step, totalSteps, log, onProgress); }
            Dictionary<string, ShaderPatchMeta> shaderMeta = LoadShaderPatchMeta(configDir);
            string shaderLangZipPath = null;
            if (m.shaderLangPack != null && !string.IsNullOrEmpty(m.shaderLangPack.file) && !string.IsNullOrEmpty(m.shaderLangPack.url))
            {
                fileIdx++; step++;
                shaderLangZipPath = Path.Combine(configDir, m.shaderLangPack.file);
                DownloadIfNeeded(m.shaderLangPack, shaderLangZipPath, fileIdx, totalFiles, step, totalSteps, log, onProgress);
            }
            if (m.shaders != null)
            {
                foreach (ShaderItem si in m.shaders)
                {
                    fileIdx++; step++;
                    string shaderDest = Path.Combine(shaderDir, si.file);
                    DownloadShaderIfNeeded(si, shaderDest, shaderMeta, fileIdx, totalFiles, step, totalSteps, log, onProgress);
                }
            }
            if (shaderLangZipPath != null && File.Exists(shaderLangZipPath) && m.shaders != null)
            {
                PatchShadersKorean(shaderDir, m.shaders, shaderLangZipPath, m.shaderLangPack.size, shaderMeta, log);
                SaveShaderPatchMeta(configDir, shaderMeta, log);
            }
            log("[4/5] 모드·리소스팩·셰이더 총 " + totalFiles + "개 동기화 완료");

            step++;
            if (onProgress != null) onProgress(step, totalSteps, "셰이더·리소스팩·서버 자동 설정 중...");
            List<string> appliedManaged;
            string texLabel = ConfigureResourcePacks(Path.Combine(gameDir, "options.txt"), m.resourcePacks, m.optionalResourcePacks, prevSettings.lastManagedResourcePacks, selectedTextureId, out appliedManaged);
            bool usePbr = (chosenTex != null && (chosenTex.isPbr || string.Equals(chosenTex.id, "spbr", StringComparison.OrdinalIgnoreCase)));
            ConfigureAllShaderPresets(shaderDir, m.shaders, usePbr, log);
            string shaderLabel = ConfigureIrisShader(Path.Combine(configDir, "iris.properties"), m.shaders, selectedShaderId);
            bool xaeroDone = prevSettings.hudXaeroDone;
            bool simpleDone = prevSettings.hudSimpleDone;
            if (!xaeroDone || !simpleDone)
            {
                ConfigureDefaultHudLayout(configDir, ref xaeroDone, ref simpleDone, log);
            }
            int appliedHudVersion = (xaeroDone && simpleDone) ? 1 : 0;
            ServersDatHelper.EnsureServer(Path.Combine(gameDir, "servers.dat"), m.serverName, m.serverAddress);

            UserSettings us = new UserSettings();
            us.selectedShaderId = selectedShaderId;
            us.selectedTextureId = chosenTex != null ? chosenTex.id : "default";
            us.ramGb = ramGb;
            us.lastSyncedVersion = m.packVersion;
            us.lastManagedResourcePacks = appliedManaged;
            us.hudLayoutVersion = appliedHudVersion;
            us.hudXaeroDone = xaeroDone;
            us.hudSimpleDone = simpleDone;
            SaveUserSettings(m, us, log);

            step = totalSteps;
            if (onProgress != null) onProgress(step, totalSteps, "준비 완료 · 공식 런처를 실행합니다");
            log("[5/5] 설정 완료 → 셰이더: " + shaderLabel + " / 화질팩: " + texLabel + " / 서버: " + m.serverName + " (" + m.serverAddress + ")");
        }

        public static ResourcePackOption FindOptionalResourcePack(List<ResourcePackOption> optionalRps, string selectedTextureId)
        {
            if (optionalRps == null || string.IsNullOrEmpty(selectedTextureId) ||
                string.Equals(selectedTextureId, "default", StringComparison.OrdinalIgnoreCase))
                return null;
            foreach (ResourcePackOption rp in optionalRps)
            {
                if (rp != null && string.Equals(rp.id, selectedTextureId, StringComparison.OrdinalIgnoreCase))
                    return rp;
            }
            return null;
        }

        private static void DownloadIfNeeded(FileItem fi, string dest, int fIdx, int fTotal, int step, int totalSteps, Action<string> log, Action<int, int, string> onProgress)
        {
            if (File.Exists(dest) && new FileInfo(dest).Length == fi.size)
            {
                if (onProgress != null) onProgress(step, totalSteps, string.Format("확인 중 ({0}/{1}) · {2}", fIdx, fTotal, fi.file));
                return;
            }
            if (onProgress != null) onProgress(step, totalSteps, string.Format("다운로드 ({0}/{1}) · {2}", fIdx, fTotal, fi.file));
            log(string.Format("  [{0}/{1}] 다운로드: {2}", fIdx, fTotal, fi.file));
            string tmp = dest + ".tmp";
            using (WebClient wc = ManifestLoader.CreateClient()) { wc.DownloadFile(fi.url, tmp); }
            if (File.Exists(dest)) File.Delete(dest);
            File.Move(tmp, dest);
        }

        private static bool TryWriteNewFileNoOverwrite(string destPath, string content)
        {
            string tmp = destPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
            File.WriteAllText(tmp, content, new UTF8Encoding(false));
            try
            {
                File.Move(tmp, destPath);
                return true;
            }
            catch (IOException)
            {
                try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
                if (File.Exists(destPath)) return false;
                throw;
            }
        }

        private struct LineSpan
        {
            public int Start;
            public int End;
            public int NewlineEnd;
        }

        private static List<LineSpan> SplitLineSpans(string text)
        {
            List<LineSpan> spans = new List<LineSpan>();
            int i = 0;
            while (i < text.Length)
            {
                int start = i;
                while (i < text.Length && text[i] != '\r' && text[i] != '\n') i++;
                int end = i;
                if (i < text.Length && text[i] == '\r') i++;
                if (i < text.Length && text[i] == '\n') i++;
                LineSpan sp = new LineSpan();
                sp.Start = start;
                sp.End = end;
                sp.NewlineEnd = i;
                spans.Add(sp);
            }
            return spans;
        }

        private static string ReplaceLinePreservingEndings(string text, LineSpan span, string replacementLine)
        {
            return text.Substring(0, span.Start) + replacementLine + text.Substring(span.End);
        }

        private static Dictionary<string, string> ParseXaeroModuleFields(string line)
        {
            Dictionary<string, string> map = new Dictionary<string, string>(StringComparer.Ordinal);
            string[] parts = line.Split(';');
            for (int i = 1; i < parts.Length; i++)
            {
                string part = parts[i];
                if (part.Length == 0) continue;
                int eq = part.IndexOf('=');
                if (eq > 0) map[part.Substring(0, eq)] = part.Substring(eq + 1);
            }
            return map;
        }

        private static string StripTomlComment(string line, out string trailingComment)
        {
            bool inQuote = false;
            for (int i = 0; i < line.Length; i++)
            {
                char c = line[i];
                if (c == '"' && (i == 0 || line[i - 1] != '\\')) inQuote = !inQuote;
                else if (c == '#' && !inQuote)
                {
                    trailingComment = line.Substring(i);
                    return line.Substring(0, i);
                }
            }
            trailingComment = "";
            return line;
        }

        private static void ConfigureDefaultHudLayout(string configDir, ref bool xaeroDone, ref bool simpleDone, Action<string> log)
        {
            const string defaultXaeroLine = "module;id=xaerominimap:minimap;x=0;y=0;centered=false;fromRight=true;fromBottom=false;flippedVer=false;flippedHor=false;";
            try
            {
                Directory.CreateDirectory(configDir);
            }
            catch (Exception ex)
            {
                if (log != null) log("[경고] config 폴더 준비 실패: " + ex.Message);
                return;
            }

            // A. Xaero's Minimap default position -> top-right (xaerohud.txt)
            if (!xaeroDone)
            {
                try
                {
                    string xaeroHudPath = Path.Combine(configDir, "xaerohud.txt");
                    bool wroteNew = false;
                    if (!File.Exists(xaeroHudPath))
                    {
                        wroteNew = TryWriteNewFileNoOverwrite(xaeroHudPath, defaultXaeroLine + "\r\n");
                        if (wroteNew && log != null) log("[HUD] Xaero 미니맵 기본 위치를 오른쪽 위로 설정했습니다.");
                    }

                    if (!wroteNew)
                    {
                        string rawXaero = File.ReadAllText(xaeroHudPath, Encoding.UTF8);
                        List<LineSpan> spans = SplitLineSpans(rawXaero);
                        int minimapIdx = -1;
                        Dictionary<string, string> minimapFields = null;

                        for (int i = 0; i < spans.Count; i++)
                        {
                            string ln = rawXaero.Substring(spans[i].Start, spans[i].End - spans[i].Start);
                            if (!ln.StartsWith("module;", StringComparison.Ordinal)) continue;
                            Dictionary<string, string> fields = ParseXaeroModuleFields(ln);
                            string idVal;
                            if (fields.TryGetValue("id", out idVal) && string.Equals(idVal, "xaerominimap:minimap", StringComparison.Ordinal))
                            {
                                minimapIdx = i;
                                minimapFields = fields;
                                break;
                            }
                        }

                        string updatedXaero = null;
                        if (minimapIdx < 0)
                        {
                            string nl = (!rawXaero.Contains("\r\n") && rawXaero.Contains("\n")) ? "\n" : "\r\n";
                            string prefix = (rawXaero.Length == 0 || rawXaero.EndsWith("\n") || rawXaero.EndsWith("\r")) ? "" : nl;
                            updatedXaero = rawXaero + prefix + defaultXaeroLine + nl;
                            if (log != null) log("[HUD] Xaero 미니맵 기본 위치를 오른쪽 위로 설정했습니다.");
                        }
                        else
                        {
                            string xVal, yVal, cVal, frVal, fbVal;
                            if (minimapFields.TryGetValue("x", out xVal) && xVal == "0" &&
                                minimapFields.TryGetValue("y", out yVal) && yVal == "0" &&
                                minimapFields.TryGetValue("centered", out cVal) && cVal == "false" &&
                                minimapFields.TryGetValue("fromRight", out frVal) && frVal == "false" &&
                                minimapFields.TryGetValue("fromBottom", out fbVal) && fbVal == "false")
                            {
                                string oldLine = rawXaero.Substring(spans[minimapIdx].Start, spans[minimapIdx].End - spans[minimapIdx].Start);
                                string newLine = Regex.Replace(oldLine, ";fromRight=false(?=;|$)", ";fromRight=true");
                                if (!string.Equals(newLine, oldLine, StringComparison.Ordinal))
                                {
                                    updatedXaero = ReplaceLinePreservingEndings(rawXaero, spans[minimapIdx], newLine);
                                    if (log != null) log("[HUD] Xaero 미니맵 위치를 오른쪽 위로 자동 조정했습니다.");
                                }
                            }
                        }

                        if (updatedXaero != null)
                        {
                            string tmpXaero = xaeroHudPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
                            File.WriteAllText(tmpXaero, updatedXaero, new UTF8Encoding(false));
                            ReplaceFileAtomically(tmpXaero, xaeroHudPath);
                        }
                    }

                    xaeroDone = true;
                }
                catch (Exception ex)
                {
                    if (log != null) log("[경고] Xaero 미니맵 기본 위치 설정 건너뜀: " + ex.Message);
                }
            }

            // B. Simple HUD Enhanced Paper Doll -> bottom-right (simplehudenhanced.toml)
            if (!simpleDone)
            {
                try
                {
                    string simpleHudPath = Path.Combine(configDir, "simplehudenhanced.toml");
                    bool wroteNew = false;
                    if (!File.Exists(simpleHudPath))
                    {
                        string[] defToml = new string[]
                        {
                            "toggleEffectsStatus = true",
                            "colorMode = \"Effect\"",
                            "toggleMovementStatus = false",
                            "toggleEquipmentStatus = false",
                            "",
                            "[uiConfig]",
                            "toggleSimpleHUDEnhanced = true",
                            "textColor = 16777215",
                            "textBackground = false",
                            "textScale = 100",
                            "textAlignment = \"Left\"",
                            "",
                            "[statusElements]",
                            "Xcords = 0",
                            "Ycords = 0",
                            "toggleLightLevel = false",
                            "togglePlayerName = false",
                            "togglePing = false",
                            "toggleTPS = false",
                            "toggleServerName = false",
                            "toggleServerAddress = false",
                            "",
                            "[statusElements.coordinates]",
                            "toggleCoordinates = true",
                            "toggleDirection = true",
                            "toggleOffset = true",
                            "toggleNetherCoordinateConversion = false",
                            "toggleChunkCoordinates = false",
                            "toggleSubChunkCoordinates = false",
                            "",
                            "[statusElements.fps]",
                            "toggleFPS = true",
                            "toggleColourFPS = false",
                            "",
                            "[statusElements.playerSpeed]",
                            "togglePlayerSpeed = true",
                            "togglePlayerVerticalSpeed = false",
                            "",
                            "[statusElements.Biome]",
                            "toggleBiome = true",
                            "toggleBiomeLabel = false",
                            "",
                            "[statusElements.gameTime]",
                            "toggleGameTime = true",
                            "toggleGameTime24Hour = false",
                            "toggleGameDayCounter = false",
                            "",
                            "[statusElements.systemTime]",
                            "toggleSystemTime = true",
                            "textScale = 100",
                            "textBackground = false",
                            "toggleSystemTime24Hour = false",
                            "",
                            "[statusElements.counters]",
                            "toggleEntityCount = false",
                            "toggleParticleCount = false",
                            "",
                            "[statusElements.counters.chunkCount]",
                            "toggleChunkCount = false",
                            "toggleTotal = true",
                            "toggleLoaded = true",
                            "",
                            "[effectsStatus]",
                            "backgroundColor = -2147483648",
                            "beneficialForegroundColor = -2130706433",
                            "harmfulForegroundColor = -2130706433",
                            "neutralForegroundColor = -2130706433",
                            "",
                            "[movementStatus]",
                            "toggleMovementStatus = false",
                            "textScale = 100",
                            "movementStatusLocationX = 0",
                            "movementStatusLocationY = 90",
                            "",
                            "[movementStatus.movementTypes]",
                            "toggleSprintStatus = true",
                            "toggleSneakStatus = true",
                            "toggleFlyingStatus = true",
                            "toggleSwimmingStatus = true",
                            "",
                            "[paperDoll]",
                            "togglePaperDoll = true",
                            "togglePaperDollTimer = true",
                            "paperDollTimeOut = 3000",
                            "textScale = 100",
                            "paperDollLocationX = 100",
                            "paperDollLocationY = 100",
                            "",
                            "[equipmentStatus]",
                            "showCount = true",
                            "showNonTools = true",
                            "textScale = 100",
                            "equipmentOrientation = \"Vertical\"",
                            "equipmentAlignment = \"Auto\"",
                            "equipmentStatusLocationX = 0",
                            "equipmentStatusLocationY = 60",
                            "",
                            "[equipmentStatus.Durability]",
                            "showDurability = true",
                            "showTotalCount = false",
                            "showDurabilityAsPercentage = false",
                            "showColour = true",
                            "showDurabilityAsBar = true",
                            "",
                            "[equipmentStatus.Durability.slots]",
                            "Head = true",
                            "Body = true",
                            "Legs = true",
                            "Boots = true",
                            "OffHand = true",
                            "MainHand = true",
                            "",
                            "[equipmentStatus.slots]",
                            "Head = true",
                            "Body = true",
                            "Legs = true",
                            "Boots = true",
                            "OffHand = true",
                            "MainHand = true"
                        };
                        wroteNew = TryWriteNewFileNoOverwrite(simpleHudPath, string.Join("\r\n", defToml) + "\r\n");
                        if (wroteNew && log != null) log("[HUD] Simple HUD 기본 배치를 설정했습니다 (좌상단 정보 / 우하단 미니 캐릭터).");
                    }

                    if (!wroteNew)
                    {
                        string rawToml = File.ReadAllText(simpleHudPath, Encoding.UTF8);
                        List<LineSpan> spans = SplitLineSpans(rawToml);
                        string curSection = "";
                        bool sawPaperDollSection = false;
                        bool sawX = false;
                        bool sawY = false;
                        bool hasDefaultX = false;
                        int ySpanIdx = -1;
                        string yLeading = "";
                        string yComment = "";

                        for (int i = 0; i < spans.Count; i++)
                        {
                            string ln = rawToml.Substring(spans[i].Start, spans[i].End - spans[i].Start);
                            string commentPart;
                            string codePart = StripTomlComment(ln, out commentPart);
                            string trimmed = codePart.Trim();
                            if (trimmed.Length == 0) continue;

                            if (trimmed.StartsWith("[") && trimmed.EndsWith("]"))
                            {
                                curSection = trimmed.Substring(1, trimmed.Length - 2).Trim();
                                if (string.Equals(curSection, "paperDoll", StringComparison.Ordinal))
                                    sawPaperDollSection = true;
                                continue;
                            }
                            if (!string.Equals(curSection, "paperDoll", StringComparison.Ordinal)) continue;

                            int eq = codePart.IndexOf('=');
                            if (eq <= 0) continue;
                            string key = codePart.Substring(0, eq).Trim();
                            string valClean = codePart.Substring(eq + 1).Trim();

                            if (string.Equals(key, "paperDollLocationX", StringComparison.Ordinal))
                            {
                                sawX = true;
                                if (valClean == "100") hasDefaultX = true;
                            }
                            else if (string.Equals(key, "paperDollLocationY", StringComparison.Ordinal))
                            {
                                sawY = true;
                                if (valClean == "0")
                                {
                                    ySpanIdx = i;
                                    int indentLen = 0;
                                    while (indentLen < ln.Length && (ln[indentLen] == ' ' || ln[indentLen] == '\t')) indentLen++;
                                    yLeading = ln.Substring(0, indentLen);
                                    yComment = commentPart.Length > 0 ? (" " + commentPart) : "";
                                }
                            }
                        }

                        if (!sawPaperDollSection || !sawX || !sawY)
                        {
                            if (log != null) log("[경고] simplehudenhanced.toml에서 [paperDoll] 좌표 키를 찾지 못해 재시도 상태로 둡니다.");
                            return;
                        }

                        if (hasDefaultX && ySpanIdx >= 0)
                        {
                            string newLine = yLeading + "paperDollLocationY = 100" + yComment;
                            string updatedToml = ReplaceLinePreservingEndings(rawToml, spans[ySpanIdx], newLine);
                            string tmpToml = simpleHudPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
                            File.WriteAllText(tmpToml, updatedToml, new UTF8Encoding(false));
                            ReplaceFileAtomically(tmpToml, simpleHudPath);
                            if (log != null) log("[HUD] Simple HUD 미니 캐릭터(Paper Doll) 위치를 오른쪽 아래로 이동했습니다.");
                        }
                    }

                    simpleDone = true;
                }
                catch (Exception ex)
                {
                    if (log != null) log("[경고] Simple HUD 기본 배치 설정 건너뜀: " + ex.Message);
                }
            }
        }

        private static void RegisterOfficialProfile(string mcDir, string gameDir, PackManifest m, string versionId, int ramGb)
        {
            string lpPath = Path.Combine(mcDir, "launcher_profiles.json");
            JavaScriptSerializer ser = new JavaScriptSerializer();
            ser.MaxJsonLength = int.MaxValue;

            Dictionary<string, object> root;
            if (File.Exists(lpPath))
            {
                File.Copy(lpPath, lpPath + ".bak", true);
                root = ser.Deserialize<Dictionary<string, object>>(File.ReadAllText(lpPath, Encoding.UTF8));
                if (root == null) root = new Dictionary<string, object>();
            }
            else
            {
                root = new Dictionary<string, object>();
                root["version"] = 3;
            }

            Dictionary<string, object> profiles;
            if (root.ContainsKey("profiles") && root["profiles"] is Dictionary<string, object>)
                profiles = (Dictionary<string, object>)root["profiles"];
            else
            {
                profiles = new Dictionary<string, object>();
                root["profiles"] = profiles;
            }

            string now = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ss.fffZ");
            Dictionary<string, object> prof = new Dictionary<string, object>();
            prof["created"] = now;
            prof["gameDir"] = gameDir;
            prof["icon"] = "Grass";
            prof["javaArgs"] = string.Format("-Xmx{0}G -XX:+UnlockExperimentalVMOptions -XX:+UseG1GC -XX:G1NewSizePercent=20 -XX:G1ReservePercent=20 -XX:MaxGCPauseMillis=50 -XX:G1HeapRegionSize=32M", ramGb);
            prof["lastUsed"] = now;
            prof["lastVersionId"] = versionId;
            prof["name"] = m.profileName;
            prof["type"] = "custom";

            profiles[m.profileId] = prof;
            File.WriteAllText(lpPath, ser.Serialize(root), new UTF8Encoding(false));
        }

        private static string ConfigureResourcePacks(string optPath, List<FileItem> coreRps, List<ResourcePackOption> optionalRps, List<string> prevManaged, string selectedTextureId, out List<string> appliedManaged)
        {
            ResourcePackOption chosenTex = FindOptionalResourcePack(optionalRps, selectedTextureId);

            // Build set of all managed packs (current + previously applied) to cleanly remove stale/renamed packs
            // and enforce priority order: [vanilla/fabric/user custom] -> [chosen HD texture] -> [core packs: Better Leaves, Fancy Crops, Fresh Animations, Korean]
            HashSet<string> managed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (prevManaged != null)
            {
                foreach (string pm in prevManaged)
                    if (!string.IsNullOrEmpty(pm)) managed.Add(pm);
            }
            if (coreRps != null)
            {
                foreach (FileItem rp in coreRps)
                    if (rp != null && !string.IsNullOrEmpty(rp.file)) managed.Add("file/" + rp.file);
            }
            if (optionalRps != null)
            {
                foreach (ResourcePackOption rp in optionalRps)
                    if (rp != null && !string.IsNullOrEmpty(rp.file)) managed.Add("file/" + rp.file);
            }

            List<string> orderedManaged = new List<string>();
            if (chosenTex != null && !string.IsNullOrEmpty(chosenTex.file))
                orderedManaged.Add("file/" + chosenTex.file);
            if (coreRps != null)
            {
                foreach (FileItem rp in coreRps)
                    if (rp != null && !string.IsNullOrEmpty(rp.file)) orderedManaged.Add("file/" + rp.file);
            }
            appliedManaged = new List<string>(orderedManaged);

            JavaScriptSerializer ser = new JavaScriptSerializer();
            List<string> preserved = new List<string>();
            HashSet<string> seenPreserved = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            string existingText = null;
            string newline = "\r\n";
            List<string> outLines = new List<string>();
            int insertIdx = -1;

            if (File.Exists(optPath))
            {
                existingText = File.ReadAllText(optPath, Encoding.UTF8);
                if (!existingText.Contains("\r\n") && existingText.Contains("\n")) newline = "\n";
                string[] rawLines = existingText.Replace("\r\n", "\n").Split('\n');
                // Drop trailing empty split element when file ends with newline
                int lineCount = rawLines.Length;
                if (lineCount > 0 && rawLines[lineCount - 1].Length == 0) lineCount--;

                for (int i = 0; i < lineCount; i++)
                {
                    string line = rawLines[i];
                    if (line.StartsWith("resourcePacks:", StringComparison.Ordinal))
                    {
                        if (insertIdx < 0) insertIdx = outLines.Count;
                        string jsonPart = line.Substring("resourcePacks:".Length).Trim();
                        try
                        {
                            List<string> parsed = ser.Deserialize<List<string>>(jsonPart);
                            if (parsed != null)
                            {
                                foreach (string val in parsed)
                                {
                                    if (!string.IsNullOrEmpty(val) && !managed.Contains(val) && !seenPreserved.Contains(val))
                                    {
                                        preserved.Add(val);
                                        seenPreserved.Add(val);
                                    }
                                }
                            }
                        }
                        catch { }
                    }
                    else
                    {
                        outLines.Add(line);
                    }
                }
            }

            if (preserved.Count == 0)
            {
                preserved.Add("vanilla");
                preserved.Add("fabric");
            }

            List<string> finalList = new List<string>();
            foreach (string p in preserved) finalList.Add(p);
            foreach (string mName in orderedManaged) finalList.Add(mName);
            string newLine = "resourcePacks:" + ser.Serialize(finalList);

            if (insertIdx >= 0 && insertIdx <= outLines.Count) outLines.Insert(insertIdx, newLine);
            else outLines.Add(newLine);

            string updated = string.Join(newline, outLines.ToArray()) + newline;
            if (existingText == null || !string.Equals(updated, existingText, StringComparison.Ordinal))
            {
                string tmp = optPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
                File.WriteAllText(tmp, updated, new UTF8Encoding(false));
                ReplaceFileAtomically(tmp, optPath);
            }

            return chosenTex != null ? (string.IsNullOrEmpty(chosenTex.label) ? chosenTex.file : chosenTex.label) : "기본 (바닐라)";
        }

        private static Dictionary<string, ShaderPatchMeta> LoadShaderPatchMeta(string configDir)
        {
            Dictionary<string, ShaderPatchMeta> map = new Dictionary<string, ShaderPatchMeta>(StringComparer.OrdinalIgnoreCase);
            try
            {
                string path = Path.Combine(configDir, "dongari-shader-meta.json");
                if (File.Exists(path))
                {
                    JavaScriptSerializer ser = new JavaScriptSerializer();
                    Dictionary<string, ShaderPatchMeta> loaded = ser.Deserialize<Dictionary<string, ShaderPatchMeta>>(File.ReadAllText(path, Encoding.UTF8));
                    if (loaded != null)
                    {
                        foreach (KeyValuePair<string, ShaderPatchMeta> kv in loaded)
                            if (kv.Value != null) map[kv.Key] = kv.Value;
                    }
                }
            }
            catch { }
            return map;
        }

        private static void SaveShaderPatchMeta(string configDir, Dictionary<string, ShaderPatchMeta> meta, Action<string> log)
        {
            try
            {
                string path = Path.Combine(configDir, "dongari-shader-meta.json");
                string tmp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
                JavaScriptSerializer ser = new JavaScriptSerializer();
                File.WriteAllText(tmp, ser.Serialize(meta), new UTF8Encoding(false));
                ReplaceFileAtomically(tmp, path);
            }
            catch (Exception ex)
            {
                if (log != null) log("[경고] 셰이더 번역 메타 저장 실패: " + ex.Message);
            }
        }

        private static void DownloadShaderIfNeeded(ShaderItem si, string dest, Dictionary<string, ShaderPatchMeta> meta, int fIdx, int fTotal, int step, int totalSteps, Action<string> log, Action<int, int, string> onProgress)
        {
            if (File.Exists(dest))
            {
                long curLen = new FileInfo(dest).Length;
                if (curLen == si.size)
                {
                    if (onProgress != null) onProgress(step, totalSteps, string.Format("확인 중 ({0}/{1}) · {2}", fIdx, fTotal, si.file));
                    // Original unpatched zip present — clear langSha256 so PatchShadersKorean injects Korean cleanly
                    if (meta != null && meta.ContainsKey(si.file) && meta[si.file] != null)
                    {
                        meta[si.file].origSize = si.size;
                        meta[si.file].langSha256 = "";
                        meta[si.file].patchedSha256 = "";
                    }
                    return;
                }
                if (meta != null && meta.ContainsKey(si.file) && meta[si.file] != null &&
                    meta[si.file].origSize == si.size && !string.IsNullOrEmpty(meta[si.file].patchedSha256))
                {
                    try
                    {
                        if (string.Equals(ComputeSha256(dest), meta[si.file].patchedSha256, StringComparison.OrdinalIgnoreCase))
                        {
                            if (onProgress != null) onProgress(step, totalSteps, string.Format("확인 중 ({0}/{1}) · {2}", fIdx, fTotal, si.file));
                            return;
                        }
                    }
                    catch { }
                }
            }
            DownloadIfNeeded(si, dest, fIdx, fTotal, step, totalSteps, log, onProgress);
            if (meta != null)
            {
                ShaderPatchMeta pm = new ShaderPatchMeta();
                pm.origSize = si.size;
                pm.langSize = 0;
                pm.langSha256 = "";
                pm.patchedSha256 = "";
                meta[si.file] = pm;
            }
        }

        private static void PatchShadersKorean(string shaderDir, List<ShaderItem> shaders, string langZipPath, long langZipSize, Dictionary<string, ShaderPatchMeta> meta, Action<string> log)
        {
            try
            {
                UTF8Encoding utf8NoBom = new UTF8Encoding(false);
                string curLangHash = ComputeSha256(langZipPath);
                using (ZipArchive langZip = ZipFile.OpenRead(langZipPath))
                {
                    foreach (ShaderItem si in shaders)
                    {
                        if (si == null || string.IsNullOrEmpty(si.id) || string.IsNullOrEmpty(si.file)) continue;
                        string shaderPath = Path.Combine(shaderDir, si.file);
                        if (!File.Exists(shaderPath)) continue;

                        if (meta.ContainsKey(si.file) && meta[si.file] != null &&
                            meta[si.file].origSize == si.size &&
                            string.Equals(meta[si.file].langSha256, curLangHash, StringComparison.OrdinalIgnoreCase) &&
                            !string.IsNullOrEmpty(meta[si.file].patchedSha256))
                        {
                            try
                            {
                                if (string.Equals(ComputeSha256(shaderPath), meta[si.file].patchedSha256, StringComparison.OrdinalIgnoreCase))
                                    continue;
                            }
                            catch { }
                        }

                        ZipArchiveEntry langEntry = langZip.GetEntry(si.id + ".lang");
                        if (langEntry == null) continue;

                        string koContent;
                        using (StreamReader sr = new StreamReader(langEntry.Open(), utf8NoBom))
                            koContent = sr.ReadToEnd();

                        string tmpZip = shaderPath + "." + Guid.NewGuid().ToString("N") + ".kotmp";
                        try
                        {
                            File.Copy(shaderPath, tmpZip, true);
                            using (FileStream fs = File.Open(tmpZip, FileMode.Open, FileAccess.ReadWrite))
                            using (ZipArchive sz = new ZipArchive(fs, ZipArchiveMode.Update, false))
                            {
                                List<ZipArchiveEntry> toRemove = new List<ZipArchiveEntry>();
                                foreach (ZipArchiveEntry e in sz.Entries)
                                {
                                    if (string.Equals(e.FullName, "shaders/lang/ko_KR.lang", StringComparison.OrdinalIgnoreCase))
                                        toRemove.Add(e);
                                }
                                foreach (ZipArchiveEntry e in toRemove) e.Delete();

                                ZipArchiveEntry added = sz.CreateEntry("shaders/lang/ko_KR.lang", CompressionLevel.Optimal);
                                using (StreamWriter sw = new StreamWriter(added.Open(), utf8NoBom))
                                    sw.Write(koContent);
                            }

                            // Verify patched zip integrity before atomic swap
                            using (ZipArchive verifyZip = ZipFile.OpenRead(tmpZip))
                            {
                                if (verifyZip.GetEntry("shaders/lang/ko_KR.lang") == null)
                                    throw new Exception("패치 검증 실패: ko_KR.lang 누락");
                            }
                            string patchedHash = ComputeSha256(tmpZip);
                            ReplaceFileAtomically(tmpZip, shaderPath);

                            ShaderPatchMeta pm = new ShaderPatchMeta();
                            pm.origSize = si.size;
                            pm.langSize = langZipSize;
                            pm.langSha256 = curLangHash;
                            pm.patchedSha256 = patchedHash;
                            meta[si.file] = pm;
                            if (log != null) log("  [셰이더 번역] 한국어 설정 메뉴 적용: " + si.file);
                        }
                        catch (Exception ex)
                        {
                            try { if (File.Exists(tmpZip)) File.Delete(tmpZip); } catch { }
                            if (log != null) log("  [경고] 셰이더 한국어 적용 건너뜀(" + si.file + "): " + ex.Message);
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                if (log != null) log("[경고] 셰이더 번역팩 로드 실패: " + ex.Message);
            }
        }

        private static void ConfigureAllShaderPresets(string shaderDir, List<ShaderItem> shaders, bool isPbr, Action<string> log)
        {
            if (shaders == null) return;
            foreach (ShaderItem si in shaders)
            {
                if (si == null || string.IsNullOrEmpty(si.id) || string.IsNullOrEmpty(si.file)) continue;
                Dictionary<string, string> overrides = new Dictionary<string, string>();
                string id = si.id.ToLowerInvariant();
                if (id == "reimagined")
                {
                    overrides["RAIN_PUDDLES"] = "1";
                    overrides["WATER_REFLECT_QUALITY"] = "2";
                    overrides["BLOCK_REFLECT_QUALITY"] = "3";
                    if (isPbr)
                    {
                        overrides["RP_MODE"] = "3";
                        overrides["POM"] = "true";
                        overrides["POM_QUALITY"] = "128";
                        overrides["POM_DISTANCE"] = "32";
                        overrides["NORMAL_MAP_STRENGTH"] = "100";
                    }
                    else
                    {
                        overrides["RP_MODE"] = "1";
                        overrides["POM"] = "false";
                    }
                }
                else if (id == "bsl")
                {
                    overrides["ADVANCED_MATERIALS"] = "true";
                    overrides["MATERIAL_FORMAT"] = "1";
                    overrides["REFLECTION"] = "2";
                    overrides["REFLECTION_TRANSLUCENT"] = "true";
                    overrides["REFLECTION_SPECULAR"] = "true";
                    overrides["SPECULAR_HIGHLIGHT"] = "2";
                    overrides["REFLECTION_RAIN"] = "true";
                    overrides["REFLECTION_RAIN_AMOUNT"] = "1.0";
                    overrides["WATER_PARALLAX"] = "true";
                    if (isPbr)
                    {
                        overrides["PARALLAX"] = "true";
                        overrides["PARALLAX_DEPTH"] = "0.25";
                        overrides["PARALLAX_QUALITY"] = "128";
                        overrides["PARALLAX_DISTANCE"] = "64";
                    }
                    else
                    {
                        overrides["PARALLAX"] = "false";
                    }
                }
                else if (id == "photon")
                {
                    overrides["RAIN_PUDDLES"] = "true";
                    overrides["ENVIRONMENT_REFLECTIONS"] = "true";
                    overrides["SKY_REFLECTIONS"] = "true";
                    overrides["WATER_PARALLAX"] = "true";
                    overrides["HARDCODED_SPECULAR"] = "true";
                    if (isPbr)
                    {
                        overrides["TEXTURE_FORMAT"] = "TEXTURE_FORMAT_LAB";
                        overrides["NORMAL_MAPPING"] = "true";
                        overrides["SPECULAR_MAPPING"] = "true";
                        overrides["POM"] = "true";
                        overrides["POM_SHADOW"] = "true";
                        overrides["POM_DEPTH"] = "0.25";
                        overrides["POM_SAMPLES"] = "40";
                        overrides["POM_DISTANCE"] = "32";
                    }
                    else
                    {
                        overrides["NORMAL_MAPPING"] = "false";
                        overrides["SPECULAR_MAPPING"] = "false";
                        overrides["POM"] = "false";
                        overrides["POM_SHADOW"] = "false";
                    }
                }
                else if (id == "bliss")
                {
                    overrides["WATER_REFLECTIONS"] = "true";
                    overrides["Specular_Reflections"] = "true";
                    overrides["Puddles"] = "true";
                    overrides["Puddle_Size"] = "1.0";
                    overrides["Screen_Space_Reflections"] = "true";
                    overrides["Sky_reflection"] = "true";
                    if (isPbr)
                    {
                        overrides["Porosity"] = "true";
                        overrides["POM"] = "true";
                        overrides["POM_DEPTH"] = "0.25";
                        overrides["MAX_ITERATIONS"] = "40";
                        overrides["MAX_DIST"] = "30.0";
                        overrides["MATERIAL_AO"] = "true";
                    }
                    else
                    {
                        overrides["Porosity"] = "false";
                        overrides["POM"] = "false";
                        overrides["MATERIAL_AO"] = "false";
                    }
                }

                if (overrides.Count == 0) continue;
                try
                {
                    string cfgPath = Path.Combine(shaderDir, si.file + ".txt");
                    MergeKeyValueFile(cfgPath, overrides);
                }
                catch (Exception ex)
                {
                    if (log != null) log("  [경고] 셰이더 프리셋 적용 실패(" + si.file + "): " + ex.Message);
                }
            }
            if (log != null) log("  [셰이더 프리셋] 4종 셰이더 빗물 웅덩이·반사 + " + (isPbr ? "LabPBR·POM 입체 모드" : "일반 고화질 반사 모드") + " 적용 완료");
        }

        private static void MergeKeyValueFile(string path, Dictionary<string, string> overrides)
        {
            List<string> lines = new List<string>();
            HashSet<string> written = new HashSet<string>(StringComparer.Ordinal);
            if (File.Exists(path))
            {
                foreach (string raw in File.ReadAllLines(path, Encoding.UTF8))
                {
                    string t = raw.Trim();
                    int eq = t.IndexOf('=');
                    if (!t.StartsWith("#") && eq > 0)
                    {
                        string k = t.Substring(0, eq).Trim();
                        if (overrides.ContainsKey(k))
                        {
                            if (!written.Contains(k))
                            {
                                lines.Add(k + "=" + overrides[k]);
                                written.Add(k);
                            }
                            continue;
                        }
                    }
                    lines.Add(raw);
                }
            }
            foreach (KeyValuePair<string, string> kv in overrides)
            {
                if (!written.Contains(kv.Key))
                    lines.Add(kv.Key + "=" + kv.Value);
            }
            string tmp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            File.WriteAllText(tmp, string.Join("\r\n", lines.ToArray()) + "\r\n", new UTF8Encoding(false));
            ReplaceFileAtomically(tmp, path);
        }

        private static string ConfigureIrisShader(string irisPropPath, List<ShaderItem> shaders, string selectedShaderId)
        {
            ShaderItem chosen = null;
            if (shaders != null && selectedShaderId != "off")
            {
                foreach (ShaderItem si in shaders)
                {
                    if (string.Equals(si.id, selectedShaderId, StringComparison.OrdinalIgnoreCase)) { chosen = si; break; }
                }
            }

            Dictionary<string, string> props = new Dictionary<string, string>();
            if (File.Exists(irisPropPath))
            {
                foreach (string line in File.ReadAllLines(irisPropPath, Encoding.UTF8))
                {
                    string t = line.Trim();
                    if (string.IsNullOrEmpty(t) || t.StartsWith("#")) continue;
                    int eq = t.IndexOf('=');
                    if (eq > 0) props[t.Substring(0, eq).Trim()] = t.Substring(eq + 1).Trim();
                }
            }

            if (chosen != null) { props["shaderPack"] = chosen.file; props["enableShaders"] = "true"; }
            else { props["enableShaders"] = "false"; }

            StringBuilder sb = new StringBuilder();
            sb.AppendLine("# Managed by McDongari Launcher");
            foreach (KeyValuePair<string, string> kv in props) sb.AppendLine(kv.Key + "=" + kv.Value);
            File.WriteAllText(irisPropPath, sb.ToString(), new UTF8Encoding(false));
            return chosen != null ? chosen.label : "사용 안 함";
        }

        public static bool LaunchOfficialMinecraft(Action<string> log)
        {
            string[] exeCandidates = new string[]
            {
                @"C:\XboxGames\Minecraft Launcher\Content\Minecraft.exe",
                @"C:\Program Files (x86)\Minecraft Launcher\MinecraftLauncher.exe",
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Microsoft\WindowsApps\Minecraft.exe")
            };
            foreach (string p in exeCandidates)
            {
                if (File.Exists(p))
                {
                    Process.Start(new ProcessStartInfo(p) { UseShellExecute = true });
                    log("공식 마인크래프트 런처를 실행했습니다.");
                    return true;
                }
            }
            try
            {
                Process.Start(new ProcessStartInfo("explorer.exe", @"shell:AppsFolder\Microsoft.4297127D64EC6_8wekyb3d8bbwe!Minecraft") { UseShellExecute = true });
                log("공식 마인크래프트 런처(Store)를 실행했습니다.");
                return true;
            }
            catch { return false; }
        }
    }

    // ---- Custom Minimalist Drawing Helpers ----
    internal static class Gfx
    {
        public static GraphicsPath RoundedRect(RectangleF r, float radius)
        {
            GraphicsPath path = new GraphicsPath();
            float d = radius * 2f;
            if (d > r.Width) d = r.Width;
            if (d > r.Height) d = r.Height;
            if (d <= 0.1f) { path.AddRectangle(r); return path; }
            path.AddArc(r.X, r.Y, d, d, 180, 90);
            path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }
    }

    internal class ShaderOptionTile : Control
    {
        public string ShaderId { get; set; }
        public string TitleText { get; set; }
        public string TagText { get; set; }
        private bool _selected;
        private bool _hovered;

        public bool Selected
        {
            get { return _selected; }
            set { if (_selected != value) { _selected = value; Invalidate(); } }
        }

        public ShaderOptionTile()
        {
            this.SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.SupportsTransparentBackColor, true);
            this.BackColor = Color.Transparent;
            this.Cursor = Cursors.Hand;
        }

        protected override void OnMouseEnter(EventArgs e) { _hovered = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hovered = false; Invalidate(); base.OnMouseLeave(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

            RectangleF rect = new RectangleF(0.5f, 0.5f, this.Width - 1.5f, this.Height - 1.5f);
            Color fill = _selected ? Color.FromArgb(255, 255, 255) : (_hovered ? Color.FromArgb(253, 252, 249) : Color.FromArgb(249, 248, 244));
            Color border = _selected ? Color.FromArgb(28, 27, 25) : (_hovered ? Color.FromArgb(196, 192, 184) : Color.FromArgb(228, 225, 217));

            using (GraphicsPath path = Gfx.RoundedRect(rect, 10f))
            {
                using (SolidBrush br = new SolidBrush(fill)) g.FillPath(br, path);
                using (Pen pen = new Pen(border, _selected ? 1.6f : 1f)) g.DrawPath(pen, path);
            }

            // Crisp modern radio indicator (16px outer ring, 6px inner dot when selected)
            float outerSize = 15.5f;
            float outerX = 14f;
            float outerY = (this.Height - outerSize) / 2f;
            RectangleF outerRect = new RectangleF(outerX, outerY, outerSize, outerSize);
            if (_selected)
            {
                using (SolidBrush br = new SolidBrush(Color.FromArgb(28, 27, 25)))
                    g.FillEllipse(br, outerRect);
                float innerSize = 5.5f;
                RectangleF innerRect = new RectangleF(
                    outerX + (outerSize - innerSize) / 2f,
                    outerY + (outerSize - innerSize) / 2f,
                    innerSize, innerSize);
                using (SolidBrush wb = new SolidBrush(Color.FromArgb(255, 255, 255)))
                    g.FillEllipse(wb, innerRect);
            }
            else
            {
                using (SolidBrush wb = new SolidBrush(Color.FromArgb(255, 255, 255)))
                    g.FillEllipse(wb, outerRect);
                Color ringCol = _hovered ? Color.FromArgb(142, 138, 130) : Color.FromArgb(194, 190, 181);
                using (Pen pen = new Pen(ringCol, 1.4f))
                    g.DrawEllipse(pen, outerRect);
            }

            string titleStr = TitleText ?? "";
            string tagStr = TagText ?? "";
            float titleX = 39f;
            float rightPad = 15f;
            float measuredTitleW = 0f;

            // Title (left-aligned, vertically centered)
            Color titleCol = _selected ? Color.FromArgb(24, 24, 23) : Color.FromArgb(72, 70, 65);
            using (Font f = new Font("맑은 고딕", 9.6f, _selected ? FontStyle.Bold : FontStyle.Regular))
            using (SolidBrush br = new SolidBrush(titleCol))
            using (StringFormat sf = new StringFormat())
            {
                sf.LineAlignment = StringAlignment.Center;
                sf.Alignment = StringAlignment.Near;
                sf.Trimming = StringTrimming.EllipsisCharacter;
                sf.FormatFlags = StringFormatFlags.NoWrap;
                measuredTitleW = g.MeasureString(titleStr, f).Width;
                float maxTitleW = string.IsNullOrEmpty(tagStr) ? (this.Width - titleX - rightPad) : Math.Min(measuredTitleW + 4f, this.Width * 0.56f);
                g.DrawString(titleStr, f, br, new RectangleF(titleX, 0.5f, maxTitleW, this.Height - 1f), sf);
            }

            // Right-aligned mood description (never collides with title)
            if (!string.IsNullOrEmpty(tagStr))
            {
                float tagX = titleX + Math.Min(measuredTitleW + 10f, this.Width * 0.56f + 6f);
                float tagW = this.Width - rightPad - tagX;
                if (tagW > 36f)
                {
                    Color tagCol = _selected ? Color.FromArgb(84, 81, 74) : Color.FromArgb(138, 134, 126);
                    using (Font f = new Font("맑은 고딕", 8.6f, FontStyle.Regular))
                    using (SolidBrush br = new SolidBrush(tagCol))
                    using (StringFormat sf = new StringFormat())
                    {
                        sf.LineAlignment = StringAlignment.Center;
                        sf.Alignment = StringAlignment.Far;
                        sf.Trimming = StringTrimming.EllipsisCharacter;
                        sf.FormatFlags = StringFormatFlags.NoWrap;
                        g.DrawString(tagStr, f, br, new RectangleF(tagX, 0.5f, tagW, this.Height - 1f), sf);
                    }
                }
            }
        }
    }

    internal class SegmentedRamBar : Control
    {
        private readonly int[] _values = new int[] { 4, 6, 8 };
        private readonly string[] _labels = new string[] { "4 GB", "6 GB", "8 GB" };
        private int _selectedIndex = 1;
        private int _hoverIndex = -1;

        public event EventHandler SelectionChanged;

        public int SelectedRamGb
        {
            get { return _values[_selectedIndex]; }
            set
            {
                if (value <= 4) _selectedIndex = 0;
                else if (value >= 8) _selectedIndex = 2;
                else _selectedIndex = 1;
                Invalidate();
            }
        }

        public SegmentedRamBar()
        {
            this.SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.SupportsTransparentBackColor, true);
            this.BackColor = Color.Transparent;
            this.Cursor = Cursors.Hand;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            int idx = (int)(e.X / (this.Width / 3f));
            if (idx < 0) idx = 0; if (idx > 2) idx = 2;
            if (idx != _hoverIndex) { _hoverIndex = idx; Invalidate(); }
            base.OnMouseMove(e);
        }

        protected override void OnMouseLeave(EventArgs e) { _hoverIndex = -1; Invalidate(); base.OnMouseLeave(e); }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            int idx = (int)(e.X / (this.Width / 3f));
            if (idx < 0) idx = 0; if (idx > 2) idx = 2;
            if (idx != _selectedIndex)
            {
                _selectedIndex = idx;
                Invalidate();
                if (SelectionChanged != null) SelectionChanged(this, EventArgs.Empty);
            }
            base.OnMouseClick(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

            RectangleF bg = new RectangleF(0.5f, 0.5f, this.Width - 1.5f, this.Height - 1.5f);
            using (GraphicsPath p = Gfx.RoundedRect(bg, 9f))
            {
                using (SolidBrush br = new SolidBrush(Color.FromArgb(236, 234, 227))) g.FillPath(br, p);
                using (Pen pen = new Pen(Color.FromArgb(222, 219, 210), 1f)) g.DrawPath(pen, p);
            }

            float segW = (this.Width - 6f) / 3f;
            for (int i = 0; i < 3; i++)
            {
                RectangleF r = new RectangleF(3f + i * segW, 3f, segW, this.Height - 6f);
                if (i == _selectedIndex)
                {
                    using (GraphicsPath p = Gfx.RoundedRect(r, 7f))
                    {
                        using (SolidBrush br = new SolidBrush(Color.FromArgb(255, 255, 255))) g.FillPath(br, p);
                        using (Pen pen = new Pen(Color.FromArgb(28, 27, 25), 1.4f)) g.DrawPath(pen, p);
                    }
                }
                else if (i == _hoverIndex)
                {
                    using (GraphicsPath p = Gfx.RoundedRect(r, 7f))
                    using (SolidBrush br = new SolidBrush(Color.FromArgb(246, 244, 239)))
                        g.FillPath(br, p);
                }

                Color tc = (i == _selectedIndex) ? Color.FromArgb(24, 24, 23) : Color.FromArgb(116, 112, 104);
                using (Font f = new Font("맑은 고딕", i == _selectedIndex ? 9.2f : 9.0f, i == _selectedIndex ? FontStyle.Bold : FontStyle.Regular))
                using (SolidBrush br = new SolidBrush(tc))
                using (StringFormat sf = new StringFormat())
                {
                    sf.Alignment = StringAlignment.Center;
                    sf.LineAlignment = StringAlignment.Center;
                    g.DrawString(_labels[i], f, br, new RectangleF(r.X, r.Y + 0.5f, r.Width, r.Height), sf);
                }
            }
        }
    }

    internal class ThinProgressBar : Control
    {
        private float _ratio = 0f;
        public void SetProgress(int cur, int max)
        {
            _ratio = (max <= 0) ? 0f : Math.Max(0f, Math.Min(1f, (float)cur / (float)max));
            Invalidate();
        }

        public ThinProgressBar()
        {
            this.SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.SupportsTransparentBackColor, true);
            this.BackColor = Color.Transparent;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            RectangleF track = new RectangleF(0, 0, this.Width - 1f, this.Height - 1f);
            using (GraphicsPath tp = Gfx.RoundedRect(track, this.Height / 2f))
            using (SolidBrush tb = new SolidBrush(Color.FromArgb(230, 227, 220)))
                g.FillPath(tb, tp);

            if (_ratio > 0.005f)
            {
                float w = Math.Max(this.Height, (this.Width - 1f) * _ratio);
                RectangleF fill = new RectangleF(0, 0, w, this.Height - 1f);
                using (GraphicsPath fp = Gfx.RoundedRect(fill, this.Height / 2f))
                using (SolidBrush fb = new SolidBrush(Color.FromArgb(28, 27, 25)))
                    g.FillPath(fb, fp);
            }
        }
    }

    internal class SegmentedTextureBar : Control
    {
        private List<string> _ids = new List<string>();
        private List<string> _labels = new List<string>();
        private int _selectedIndex = 0;
        private int _hoverIndex = -1;

        public event EventHandler SelectionChanged;

        public SegmentedTextureBar()
        {
            this.SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.SupportsTransparentBackColor, true);
            this.BackColor = Color.Transparent;
            this.Cursor = Cursors.Hand;
        }

        public void SetOptions(List<string> ids, List<string> labels)
        {
            _ids = ids ?? new List<string>();
            _labels = labels ?? new List<string>();
            if (_selectedIndex >= _ids.Count) _selectedIndex = 0;
            Invalidate();
        }

        public string SelectedId
        {
            get { return (_ids.Count > 0 && _selectedIndex >= 0 && _selectedIndex < _ids.Count) ? _ids[_selectedIndex] : "default"; }
            set
            {
                int found = 0;
                for (int i = 0; i < _ids.Count; i++)
                {
                    if (string.Equals(_ids[i], value, StringComparison.OrdinalIgnoreCase)) { found = i; break; }
                }
                if (_selectedIndex != found)
                {
                    _selectedIndex = found;
                    Invalidate();
                    if (SelectionChanged != null) SelectionChanged(this, EventArgs.Empty);
                }
                else
                {
                    Invalidate();
                }
            }
        }

        private int HitIndex(int x)
        {
            if (_ids.Count == 0 || this.Width <= 6) return 0;
            float segW = (this.Width - 6f) / _ids.Count;
            int idx = (int)((x - 3f) / segW);
            if (idx < 0) idx = 0;
            if (idx >= _ids.Count) idx = _ids.Count - 1;
            return idx;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (_ids.Count == 0 || this.Width <= 6) return;
            int idx = HitIndex(e.X);
            if (idx != _hoverIndex) { _hoverIndex = idx; Invalidate(); }
            base.OnMouseMove(e);
        }

        protected override void OnMouseLeave(EventArgs e) { _hoverIndex = -1; Invalidate(); base.OnMouseLeave(e); }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            if (_ids.Count == 0 || this.Width <= 6) return;
            int idx = HitIndex(e.X);
            if (idx != _selectedIndex)
            {
                _selectedIndex = idx;
                Invalidate();
                if (SelectionChanged != null) SelectionChanged(this, EventArgs.Empty);
            }
            base.OnMouseClick(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

            RectangleF bg = new RectangleF(0.5f, 0.5f, this.Width - 1.5f, this.Height - 1.5f);
            using (GraphicsPath p = Gfx.RoundedRect(bg, 9f))
            {
                using (SolidBrush br = new SolidBrush(Color.FromArgb(236, 234, 227))) g.FillPath(br, p);
                using (Pen pen = new Pen(Color.FromArgb(222, 219, 210), 1f)) g.DrawPath(pen, p);
            }

            if (_ids.Count == 0) return;
            float segW = (this.Width - 6f) / _ids.Count;
            for (int i = 0; i < _ids.Count; i++)
            {
                RectangleF r = new RectangleF(3f + i * segW, 3f, segW, this.Height - 6f);
                if (i == _selectedIndex)
                {
                    using (GraphicsPath p = Gfx.RoundedRect(r, 7f))
                    {
                        using (SolidBrush br = new SolidBrush(Color.FromArgb(255, 255, 255))) g.FillPath(br, p);
                        using (Pen pen = new Pen(Color.FromArgb(28, 27, 25), 1.4f)) g.DrawPath(pen, p);
                    }
                }
                else if (i == _hoverIndex)
                {
                    using (GraphicsPath p = Gfx.RoundedRect(r, 7f))
                    using (SolidBrush br = new SolidBrush(Color.FromArgb(246, 244, 239)))
                        g.FillPath(br, p);
                }

                string lbl = (i < _labels.Count && _labels[i] != null) ? _labels[i] : "";
                Color tc = (i == _selectedIndex) ? Color.FromArgb(24, 24, 23) : Color.FromArgb(116, 112, 104);
                using (Font f = new Font("맑은 고딕", i == _selectedIndex ? 8.9f : 8.7f, i == _selectedIndex ? FontStyle.Bold : FontStyle.Regular))
                using (SolidBrush br = new SolidBrush(tc))
                using (StringFormat sf = new StringFormat())
                {
                    sf.Alignment = StringAlignment.Center;
                    sf.LineAlignment = StringAlignment.Center;
                    sf.Trimming = StringTrimming.EllipsisCharacter;
                    sf.FormatFlags = StringFormatFlags.NoWrap;
                    g.DrawString(lbl, f, br, new RectangleF(r.X + 2f, r.Y + 0.5f, r.Width - 4f, r.Height), sf);
                }
            }
        }
    }

    internal class MinimalPrimaryButton : Control
    {
        private bool _hovered;
        private bool _pressed;
        private bool _busy;

        public bool Busy
        {
            get { return _busy; }
            set { _busy = value; this.Cursor = value ? Cursors.Default : Cursors.Hand; Invalidate(); }
        }

        public MinimalPrimaryButton()
        {
            this.SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.SupportsTransparentBackColor, true);
            this.BackColor = Color.Transparent;
            this.Cursor = Cursors.Hand;
        }

        protected override void OnMouseEnter(EventArgs e) { _hovered = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hovered = false; _pressed = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { if (!_busy) { _pressed = true; Invalidate(); } base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { _pressed = false; Invalidate(); base.OnMouseUp(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

            RectangleF rect = new RectangleF(0.5f, 0.5f, this.Width - 1.5f, this.Height - 1.5f);
            Color fill;
            if (_busy) fill = Color.FromArgb(214, 211, 202);
            else if (_pressed) fill = Color.FromArgb(14, 14, 13);
            else if (_hovered) fill = Color.FromArgb(48, 46, 42);
            else fill = Color.FromArgb(28, 27, 25);

            using (GraphicsPath path = Gfx.RoundedRect(rect, 11f))
            using (SolidBrush br = new SolidBrush(fill))
                g.FillPath(br, path);

            Color tc = _busy ? Color.FromArgb(120, 117, 110) : Color.FromArgb(250, 249, 245);
            using (Font f = new Font("맑은 고딕", 10.6f, FontStyle.Bold))
            using (SolidBrush br = new SolidBrush(tc))
            using (StringFormat sf = new StringFormat())
            {
                sf.Alignment = StringAlignment.Center;
                sf.LineAlignment = StringAlignment.Center;
                g.DrawString(this.Text, f, br, new RectangleF(0f, 0.5f, this.Width, this.Height), sf);
            }
        }
    }

    internal class MinimalLauncherForm : Form
    {
        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);
        [DllImport("user32.dll")]
        private static extern bool ReleaseCapture();
        [DllImport("user32.dll")]
        private static extern IntPtr SendMessage(IntPtr hWnd, int msg, int wParam, int lParam);

        private PackManifest _manifest;
        private List<ShaderOptionTile> _tiles = new List<ShaderOptionTile>();
        private SegmentedTextureBar _texBar;
        private Label _texHint;
        private SegmentedRamBar _ramBar;
        private ThinProgressBar _progress;
        private Label _statusLbl;
        private Label _srvHint;
        private Label _verFoot;
        private Panel _patchBanner;
        private bool _patchBannerHover = false;
        private bool _patchHasNew = false;
        private Panel _guideBanner;
        private bool _guideBannerHover = false;
        private Label _linkFolder, _sep3, _linkLog;
        private MinimalPrimaryButton _playBtn;
        private StringBuilder _logHistory = new StringBuilder();
        private bool _isRunning = false;

        private static readonly Color BgCanvas = Color.FromArgb(245, 243, 238);
        private static readonly Color BorderSubtle = Color.FromArgb(222, 219, 210);
        private static readonly Color TextPrimary = Color.FromArgb(24, 24, 23);
        private static readonly Color TextMuted = Color.FromArgb(132, 128, 119);

        public MinimalLauncherForm(PackManifest manifest)
        {
            _manifest = manifest;
            this.SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
            BuildUi();
            LoadSavedSelection();
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            try
            {
                // Windows 11 native rounded corners + light mode shadow
                int pref = 2; // DWMWCP_ROUND
                DwmSetWindowAttribute(this.Handle, 33, ref pref, sizeof(int));
                int dark = 0;
                DwmSetWindowAttribute(this.Handle, 20, ref dark, sizeof(int));
            }
            catch { }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (Pen pen = new Pen(BorderSubtle, 1f))
                g.DrawRectangle(pen, 0, 0, this.Width - 1, this.Height - 1);
            using (Pen div = new Pen(Color.FromArgb(232, 229, 222), 1f))
                g.DrawLine(div, 28, 90, this.Width - 28, 90);
        }

        private void DragWindow(object sender, MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                ReleaseCapture();
                SendMessage(this.Handle, 0xA1, 0x2, 0);
            }
        }

        private void BuildUi()
        {
            int pad = 28;
            int w = 468;
            int contentW = w - pad * 2;

            this.Text = _manifest.appName;
            this.AutoScaleMode = AutoScaleMode.None;
            this.FormBorderStyle = FormBorderStyle.None;
            this.StartPosition = FormStartPosition.CenterScreen;
            this.BackColor = BgCanvas;
            this.ForeColor = TextPrimary;
            this.Font = new Font("맑은 고딕", 9f);
            this.MouseDown += DragWindow;
            try { this.Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }

            // Minimal window controls (top-right)
            Label closeBtn = CreateWinBtn("×", w - 40, 10);
            closeBtn.Click += delegate { this.Close(); };
            this.Controls.Add(closeBtn);

            Label minBtn = CreateWinBtn("—", w - 72, 10);
            minBtn.Font = new Font("맑은 고딕", 9f);
            minBtn.Click += delegate { this.WindowState = FormWindowState.Minimized; };
            this.Controls.Add(minBtn);

            // Hero Header (no box, pure typography + mascot logo)
            PictureBox emblem = new PictureBox();
            emblem.Location = new Point(pad - 2, 22);
            emblem.Size = new Size(52, 52);
            emblem.BackColor = Color.Transparent;
            emblem.Image = CreateMinimalEmblem(52);
            emblem.MouseDown += DragWindow;
            this.Controls.Add(emblem);

            Label title = new Label();
            title.UseMnemonic = false;
            title.Text = _manifest.appName;
            title.Font = new Font("맑은 고딕", 17.2f, FontStyle.Bold);
            title.ForeColor = TextPrimary;
            title.Location = new Point(pad + 58, 23);
            title.AutoSize = true;
            title.MouseDown += DragWindow;
            this.Controls.Add(title);

            string mcVer = string.IsNullOrEmpty(_manifest.minecraftVersion) ? "26.3" : _manifest.minecraftVersion;
            Panel verPill = CreatePillBadge(mcVer, Color.FromArgb(234, 231, 224), Color.FromArgb(98, 94, 86),
                pad + 58 + title.PreferredWidth + 2, 30);
            verPill.MouseDown += DragWindow;
            this.Controls.Add(verPill);

            Label sub = new Label();
            sub.UseMnemonic = false;
            sub.Text = "농사 · 계절 · 낚시 · 야생동물 · 모션";
            sub.Font = new Font("맑은 고딕", 9f);
            sub.ForeColor = Color.FromArgb(118, 114, 106);
            sub.Location = new Point(pad + 60, 58);
            sub.AutoSize = true;
            sub.MouseDown += DragWindow;
            this.Controls.Add(sub);

            // Prominent clickable Latest Patch Note Banner right below header
            int y = 102;
            _patchBanner = new Panel();
            _patchBanner.Location = new Point(pad, y);
            _patchBanner.Size = new Size(contentW, 42);
            _patchBanner.BackColor = Color.Transparent;
            _patchBanner.Cursor = Cursors.Hand;
            _patchBanner.MouseEnter += delegate { _patchBannerHover = true; _patchBanner.Invalidate(); };
            _patchBanner.MouseLeave += delegate { _patchBannerHover = false; _patchBanner.Invalidate(); };
            _patchBanner.Click += OnShowPatchNotesClick;
            _patchBanner.Paint += PaintPatchBanner;
            this.Controls.Add(_patchBanner);

            // Prominent clickable Mods & Usage Guide Banner right below Patch Banner
            y += 50;
            _guideBanner = new Panel();
            _guideBanner.Location = new Point(pad, y);
            _guideBanner.Size = new Size(contentW, 42);
            _guideBanner.BackColor = Color.Transparent;
            _guideBanner.Cursor = Cursors.Hand;
            _guideBanner.MouseEnter += delegate { _guideBannerHover = true; _guideBanner.Invalidate(); };
            _guideBanner.MouseLeave += delegate { _guideBannerHover = false; _guideBanner.Invalidate(); };
            _guideBanner.Click += OnShowModsClick;
            _guideBanner.Paint += PaintGuideBanner;
            this.Controls.Add(_guideBanner);

            // SHADER section
            y += 56;
            Label shHead = new Label();
            shHead.UseMnemonic = false;
            shHead.Text = "SHADER";
            shHead.Font = new Font("Segoe UI", 8.4f, FontStyle.Bold);
            shHead.ForeColor = Color.FromArgb(118, 114, 106);
            shHead.Location = new Point(pad, y);
            shHead.AutoSize = true;
            this.Controls.Add(shHead);

            _srvHint = new Label();
            _srvHint.UseMnemonic = false;
            _srvHint.Text = "● " + _manifest.serverAddress;
            _srvHint.Font = new Font("Segoe UI", 8.4f, FontStyle.Regular);
            _srvHint.ForeColor = Color.FromArgb(77, 124, 82);
            _srvHint.AutoSize = true;
            _srvHint.Location = new Point(w - pad - _srvHint.PreferredWidth, y);
            this.Controls.Add(_srvHint);

            y += 22;
            if (_manifest.shaders != null)
            {
                foreach (ShaderItem si in _manifest.shaders)
                {
                    string rawLabel = si.label ?? si.file ?? "";
                    string mainTitle = rawLabel;
                    string tag = "";
                    int openParen = rawLabel.IndexOf('(');
                    if (openParen > 0)
                    {
                        mainTitle = rawLabel.Substring(0, openParen).Trim();
                        tag = rawLabel.Substring(openParen + 1).TrimEnd(')').Trim();
                    }
                    AddShaderTile(si.id, mainTitle, tag, pad, y, contentW);
                    y += 45;
                }
            }
            AddShaderTile("off", "셰이더 사용 안 함", "기본 그래픽 · 최고 프레임", pad, y, contentW);
            y += 53;

            // TEXTURE (selectable HD resource pack) section
            Label texHead = new Label();
            texHead.UseMnemonic = false;
            texHead.Text = "TEXTURE";
            texHead.Font = new Font("Segoe UI", 8.4f, FontStyle.Bold);
            texHead.ForeColor = Color.FromArgb(118, 114, 106);
            texHead.Location = new Point(pad, y);
            texHead.AutoSize = true;
            this.Controls.Add(texHead);

            _texHint = new Label();
            _texHint.UseMnemonic = false;
            _texHint.Text = "바닐라 기본 · 모드와 가장 자연스러움";
            _texHint.Font = new Font("맑은 고딕", 8.4f, FontStyle.Regular);
            _texHint.ForeColor = Color.FromArgb(108, 104, 96);
            _texHint.AutoSize = true;
            _texHint.Location = new Point(w - pad - _texHint.PreferredWidth, y - 1);
            this.Controls.Add(_texHint);

            y += Math.Max(21, Math.Max(texHead.PreferredHeight, _texHint.PreferredHeight) + 5);
            _texBar = new SegmentedTextureBar();
            _texBar.Location = new Point(pad, y);
            _texBar.Size = new Size(contentW, 36);
            PopulateTextureBar("default");
            _texBar.SelectionChanged += delegate { UpdateTextureHint(); };
            this.Controls.Add(_texBar);

            y += 50;

            // MEMORY section (inline sleek segmented control)
            Label memHead = new Label();
            memHead.UseMnemonic = false;
            memHead.Text = "MEMORY";
            memHead.Font = new Font("Segoe UI", 8.4f, FontStyle.Bold);
            memHead.ForeColor = Color.FromArgb(118, 114, 106);
            memHead.Location = new Point(pad, y + 10);
            memHead.AutoSize = true;
            this.Controls.Add(memHead);

            _ramBar = new SegmentedRamBar();
            _ramBar.Location = new Point(w - pad - 234, y);
            _ramBar.Size = new Size(234, 36);
            this.Controls.Add(_ramBar);

            y += 50;

            // Status line + razor-thin progress bar
            _statusLbl = new Label();
            _statusLbl.UseMnemonic = false;
            _statusLbl.Text = string.Format("준비 완료 · 모드 {0} · 리소스팩 {1} · 셰이더 {2}",
                _manifest.mods.Count, _manifest.resourcePacks.Count, _manifest.shaders.Count);
            _statusLbl.Font = new Font("맑은 고딕", 8.8f);
            _statusLbl.ForeColor = Color.FromArgb(118, 114, 106);
            _statusLbl.Location = new Point(pad, y);
            _statusLbl.MaximumSize = new Size(contentW, 0);
            _statusLbl.AutoSize = true;
            this.Controls.Add(_statusLbl);

            y += Math.Max(22, _statusLbl.PreferredHeight + 5);
            _progress = new ThinProgressBar();
            _progress.Location = new Point(pad, y);
            _progress.Size = new Size(contentW, 5);
            this.Controls.Add(_progress);

            y += 15;
            // Primary CTA Button
            _playBtn = new MinimalPrimaryButton();
            _playBtn.Text = "업데이트 및 게임 시작";
            _playBtn.Location = new Point(pad, y);
            _playBtn.Size = new Size(contentW, 44);
            _playBtn.Click += OnPlayClick;
            this.Controls.Add(_playBtn);

            y += 54;
            // Clean minimal footer links (both Patch Notes and Mods Guide promoted to top banners)
            _linkFolder = CreateFooterLink("게임 폴더", pad, y);
            _linkFolder.Click += OnOpenFolderClick;
            this.Controls.Add(_linkFolder);

            _sep3 = CreateFooterSep(pad + 68, y);
            this.Controls.Add(_sep3);

            _linkLog = CreateFooterLink("실행 로그", pad + 82, y);
            _linkLog.Click += OnShowLogClick;
            this.Controls.Add(_linkLog);

            _verFoot = new Label();
            _verFoot.UseMnemonic = false;
            _verFoot.Text = "v" + _manifest.packVersion;
            _verFoot.Font = new Font("Segoe UI", 8.6f, FontStyle.Bold);
            _verFoot.ForeColor = Color.FromArgb(142, 138, 130);
            _verFoot.AutoSize = true;
            _verFoot.Cursor = Cursors.Hand;
            _verFoot.Location = new Point(w - pad - _verFoot.PreferredWidth, y + 1);
            _verFoot.Click += OnShowPatchNotesClick;
            this.Controls.Add(_verFoot);

            this.ClientSize = new Size(w, y + 28);
            AppendLog("마크동아리 런처 v" + _manifest.packVersion + " 초기화 완료");
        }

        private Label CreateWinBtn(string txt, int x, int y)
        {
            Label l = new Label();
            l.Text = txt;
            l.Font = new Font("Segoe UI", 12f);
            l.ForeColor = TextMuted;
            l.BackColor = Color.Transparent;
            l.TextAlign = ContentAlignment.MiddleCenter;
            l.Location = new Point(x, y);
            l.Size = new Size(28, 28);
            l.Cursor = Cursors.Hand;
            l.MouseEnter += delegate { l.ForeColor = TextPrimary; };
            l.MouseLeave += delegate { l.ForeColor = TextMuted; };
            return l;
        }

        private Label CreateFooterLink(string txt, int x, int y)
        {
            Label l = new Label();
            l.UseMnemonic = false;
            l.Text = txt;
            l.Font = new Font("맑은 고딕", 8.8f);
            l.ForeColor = Color.FromArgb(118, 114, 106);
            l.Location = new Point(x, y);
            l.AutoSize = true;
            l.Cursor = Cursors.Hand;
            l.MouseEnter += delegate { l.ForeColor = TextPrimary; };
            l.MouseLeave += delegate { l.ForeColor = Color.FromArgb(118, 114, 106); };
            return l;
        }

        private Label CreateFooterSep(int x, int y)
        {
            Label l = new Label();
            l.Text = "·";
            l.Font = new Font("맑은 고딕", 8.8f);
            l.ForeColor = Color.FromArgb(196, 192, 184);
            l.Location = new Point(x, y);
            l.AutoSize = true;
            return l;
        }

        private void AddShaderTile(string id, string title, string tag, int x, int y, int width)
        {
            ShaderOptionTile tile = new ShaderOptionTile();
            tile.ShaderId = id;
            tile.TitleText = title;
            tile.TagText = tag;
            tile.Location = new Point(x, y);
            tile.Size = new Size(width, 39);
            tile.Click += delegate { SelectShader(id); };
            this.Controls.Add(tile);
            _tiles.Add(tile);
        }

        private void PopulateTextureBar(string preferredId)
        {
            if (_texBar == null) return;
            List<string> texIds = new List<string>();
            List<string> texLabels = new List<string>();
            texIds.Add("default");
            texLabels.Add("기본");
            if (_manifest.optionalResourcePacks != null)
            {
                foreach (ResourcePackOption opt in _manifest.optionalResourcePacks)
                {
                    if (opt == null || string.IsNullOrEmpty(opt.id)) continue;
                    texIds.Add(opt.id);
                    texLabels.Add(!string.IsNullOrEmpty(opt.shortLabel) ? opt.shortLabel : (opt.label ?? opt.id));
                }
            }
            _texBar.SetOptions(texIds, texLabels);
            _texBar.SelectedId = preferredId;
            UpdateTextureHint();
        }

        public void SelectTexture(string id)
        {
            if (_texBar != null)
            {
                _texBar.SelectedId = id;
                UpdateTextureHint();
            }
        }

        private void UpdateTextureHint()
        {
            if (_texBar == null || _texHint == null) return;
            string sel = _texBar.SelectedId;
            ResourcePackOption opt = SyncEngine.FindOptionalResourcePack(_manifest.optionalResourcePacks, sel);
            _texHint.Text = (opt != null && !string.IsNullOrEmpty(opt.label))
                ? opt.label
                : "바닐라 기본 · 모드와 가장 자연스러움";
            int w = this.ClientSize.Width > 0 ? this.ClientSize.Width : 468;
            _texHint.Location = new Point(w - 28 - _texHint.PreferredWidth, _texHint.Location.Y);
        }

        private void SelectShader(string id)
        {
            foreach (ShaderOptionTile t in _tiles)
                t.Selected = string.Equals(t.ShaderId, id, StringComparison.OrdinalIgnoreCase);
        }

        private string GetSelectedShaderId()
        {
            foreach (ShaderOptionTile t in _tiles)
                if (t.Selected) return t.ShaderId;
            return "off";
        }

        private Bitmap CreateMinimalEmblem(int size)
        {
            try
            {
                Assembly asm = Assembly.GetExecutingAssembly();
                using (Stream s = asm.GetManifestResourceStream("logo.png"))
                {
                    if (s != null)
                    {
                        using (Image src = Image.FromStream(s))
                        {
                            Bitmap dst = new Bitmap(size, size);
                            using (Graphics g = Graphics.FromImage(dst))
                            {
                                g.Clear(Color.Transparent);
                                g.SmoothingMode = SmoothingMode.HighQuality;
                                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                                g.DrawImage(src, 0, 0, size, size);
                            }
                            return dst;
                        }
                    }
                }
            }
            catch { }

            Bitmap bmp = new Bitmap(size, size);
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                RectangleF full = new RectangleF(1f, 1f, size - 2f, size - 2f);
                using (GraphicsPath clip = Gfx.RoundedRect(full, 10f))
                {
                    g.SetClip(clip);
                    using (SolidBrush dirt = new SolidBrush(Color.FromArgb(138, 109, 82)))
                        g.FillRectangle(dirt, full);
                    using (SolidBrush top = new SolidBrush(Color.FromArgb(95, 138, 92)))
                        g.FillRectangle(top, 0, 0, size, size * 0.42f);
                }
            }
            return bmp;
        }

        private void LoadSavedSelection()
        {
            UserSettings us = SyncEngine.LoadUserSettings(_manifest);
            SelectShader(us.selectedShaderId);
            bool any = false;
            foreach (ShaderOptionTile t in _tiles) if (t.Selected) any = true;
            if (!any && _tiles.Count > 0) _tiles[0].Selected = true;
            if (_texBar != null) _texBar.SelectedId = us.selectedTextureId;
            UpdateTextureHint();
            _ramBar.SelectedRamGb = us.ramGb;
            RefreshManifestDisplay(us.lastSyncedVersion);
        }

        private void PaintPatchBanner(object sender, PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

            RectangleF rect = new RectangleF(0.5f, 0.5f, _patchBanner.Width - 1.5f, _patchBanner.Height - 1.5f);
            Color fill = _patchBannerHover ? Color.FromArgb(255, 255, 255) : (_patchHasNew ? Color.FromArgb(252, 253, 251) : Color.FromArgb(255, 255, 255));
            Color border = _patchBannerHover
                ? Color.FromArgb(28, 27, 25)
                : (_patchHasNew ? Color.FromArgb(146, 178, 148) : Color.FromArgb(224, 221, 213));

            using (GraphicsPath gp = Gfx.RoundedRect(rect, 10f))
            {
                using (SolidBrush br = new SolidBrush(fill)) g.FillPath(br, gp);
                using (Pen pen = new Pen(border, _patchHasNew ? 1.25f : 1f)) g.DrawPath(pen, gp);
            }

            // Left badge pill: NEW v1.4.0 (olive) or v1.4.0 (matte ink)
            string badgeTxt = _patchHasNew ? ("NEW v" + _manifest.packVersion) : ("v" + _manifest.packVersion);
            float bw;
            float bh = 22f;
            float bx = 12f;
            float by = (_patchBanner.Height - bh) / 2f;
            using (Font bf = new Font("Segoe UI", 8f, FontStyle.Bold))
            using (StringFormat csf = new StringFormat())
            {
                csf.Alignment = StringAlignment.Center;
                csf.LineAlignment = StringAlignment.Center;
                SizeF bSz = g.MeasureString(badgeTxt, bf);
                bw = bSz.Width + 12f;
                Color badgeBg = _patchHasNew ? Color.FromArgb(77, 124, 82) : Color.FromArgb(28, 27, 25);
                using (GraphicsPath bp = Gfx.RoundedRect(new RectangleF(bx, by, bw, bh), 6f))
                using (SolidBrush br = new SolidBrush(badgeBg))
                    g.FillPath(br, bp);
                using (SolidBrush tb = new SolidBrush(Color.FromArgb(250, 249, 245)))
                    g.DrawString(badgeTxt, bf, tb, new RectangleF(bx, by + 0.5f, bw, bh), csf);
            }

            // Right label: 패치노트 ›
            string rightTxt = "패치노트 ›";
            float rx;
            using (Font rf = new Font("맑은 고딕", 8.5f, FontStyle.Bold))
            using (SolidBrush rb = new SolidBrush(_patchBannerHover ? TextPrimary : Color.FromArgb(108, 104, 96)))
            using (StringFormat rsf = new StringFormat())
            {
                rsf.Alignment = StringAlignment.Far;
                rsf.LineAlignment = StringAlignment.Center;
                SizeF rSz = g.MeasureString(rightTxt, rf);
                rx = _patchBanner.Width - rSz.Width - 13f;
                g.DrawString(rightTxt, rf, rb, new RectangleF(rx - 4f, 0.5f, rSz.Width + 4f, _patchBanner.Height), rsf);
            }

            // Center title of latest patch note (clipped with ellipsis cleanly)
            string latestTitle = "최신 변경사항 확인하기";
            if (_manifest.patchNotes != null && _manifest.patchNotes.Count > 0 && !string.IsNullOrEmpty(_manifest.patchNotes[0].title))
                latestTitle = _manifest.patchNotes[0].title;

            float tx = bx + bw + 10f;
            float tw = rx - tx - 10f;
            if (tw > 40f)
            {
                using (Font tf = new Font("맑은 고딕", 9.1f, FontStyle.Bold))
                using (SolidBrush tb = new SolidBrush(TextPrimary))
                using (StringFormat sf = new StringFormat())
                {
                    sf.Trimming = StringTrimming.EllipsisCharacter;
                    sf.FormatFlags = StringFormatFlags.NoWrap;
                    sf.LineAlignment = StringAlignment.Center;
                    g.DrawString(latestTitle, tf, tb, new RectangleF(tx, 0.5f, tw, _patchBanner.Height), sf);
                }
            }
        }

        private void PaintGuideBanner(object sender, PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

            RectangleF rect = new RectangleF(0.5f, 0.5f, _guideBanner.Width - 1.5f, _guideBanner.Height - 1.5f);
            Color fill = _guideBannerHover ? Color.FromArgb(255, 255, 255) : Color.FromArgb(251, 250, 247);
            Color border = _guideBannerHover ? Color.FromArgb(28, 27, 25) : Color.FromArgb(224, 221, 213);

            using (GraphicsPath gp = Gfx.RoundedRect(rect, 10f))
            {
                using (SolidBrush br = new SolidBrush(fill)) g.FillPath(br, gp);
                using (Pen pen = new Pen(border, 1f)) g.DrawPath(pen, gp);
            }

            // Left warm sand pill badge: 가이드
            string badgeTxt = "가이드";
            float bw;
            float bh = 22f;
            float bx = 12f;
            float by = (_guideBanner.Height - bh) / 2f;
            using (Font bf = new Font("맑은 고딕", 8f, FontStyle.Bold))
            using (StringFormat csf = new StringFormat())
            {
                csf.Alignment = StringAlignment.Center;
                csf.LineAlignment = StringAlignment.Center;
                SizeF bSz = g.MeasureString(badgeTxt, bf);
                bw = bSz.Width + 12f;
                using (GraphicsPath bp = Gfx.RoundedRect(new RectangleF(bx, by, bw, bh), 6f))
                using (SolidBrush br = new SolidBrush(Color.FromArgb(238, 232, 220)))
                    g.FillPath(br, bp);
                using (SolidBrush tb = new SolidBrush(Color.FromArgb(118, 86, 44)))
                    g.DrawString(badgeTxt, bf, tb, new RectangleF(bx, by + 0.5f, bw, bh), csf);
            }

            // Right label: 사용법 ›
            string rightTxt = "사용법 ›";
            float rx;
            using (Font rf = new Font("맑은 고딕", 8.5f, FontStyle.Bold))
            using (SolidBrush rb = new SolidBrush(_guideBannerHover ? TextPrimary : Color.FromArgb(108, 104, 96)))
            using (StringFormat rsf = new StringFormat())
            {
                rsf.Alignment = StringAlignment.Far;
                rsf.LineAlignment = StringAlignment.Center;
                SizeF rSz = g.MeasureString(rightTxt, rf);
                rx = _guideBanner.Width - rSz.Width - 13f;
                g.DrawString(rightTxt, rf, rb, new RectangleF(rx - 4f, 0.5f, rSz.Width + 4f, _guideBanner.Height), rsf);
            }

            // Count featured mods
            int featured = 0;
            if (_manifest.mods != null)
            {
                foreach (FileItem fi in _manifest.mods)
                    if (!string.IsNullOrEmpty(fi.category) && fi.category != "기반 라이브러리") featured++;
            }
            string titleTxt = string.Format("모드 {0}종 안내 · 단축키 · 공략", featured > 0 ? featured : _manifest.mods.Count);
            float tx = bx + bw + 10f;
            float tw = rx - tx - 10f;
            using (Font tf = new Font("맑은 고딕", 9.1f, FontStyle.Bold))
            using (SolidBrush tb = new SolidBrush(TextPrimary))
            using (StringFormat sf = new StringFormat())
            {
                sf.Trimming = StringTrimming.EllipsisCharacter;
                sf.FormatFlags = StringFormatFlags.NoWrap;
                sf.LineAlignment = StringAlignment.Center;
                g.DrawString(titleTxt, tf, tb, new RectangleF(tx, 0.5f, tw, _guideBanner.Height), sf);
            }
        }

        private void RefreshManifestDisplay(string lastSyncedVer)
        {
            if (this.InvokeRequired)
            {
                this.BeginInvoke(new Action<string>(RefreshManifestDisplay), lastSyncedVer);
                return;
            }
            int w = this.ClientSize.Width;
            int pad = 28;
            _verFoot.Text = "v" + _manifest.packVersion;
            _verFoot.Location = new Point(w - pad - _verFoot.PreferredWidth, _verFoot.Location.Y);

            _srvHint.Text = "● " + _manifest.serverAddress;
            _srvHint.Location = new Point(w - pad - _srvHint.PreferredWidth, _srvHint.Location.Y);

            _patchHasNew = !string.Equals(lastSyncedVer, _manifest.packVersion, StringComparison.OrdinalIgnoreCase);
            _patchBanner.Invalidate();
            _guideBanner.Invalidate();

            if (_patchHasNew)
            {
                _statusLbl.Text = string.Format("새 버전 v{0} 업데이트 가능 · 모드 {1} · 셰이더 {2}",
                    _manifest.packVersion, _manifest.mods.Count, _manifest.shaders.Count);
            }
            else
            {
                _statusLbl.Text = string.Format("최신 상태 (v{0}) · 모드 {1} · 리소스팩 {2} · 셰이더 {3}",
                    _manifest.packVersion, _manifest.mods.Count, _manifest.resourcePacks.Count, _manifest.shaders.Count);
            }

            // Reflow footer links cleanly
            int fx = pad;
            int fy = _linkFolder.Location.Y;
            Label[] footItems = new Label[] { _linkFolder, _sep3, _linkLog };
            foreach (Label fl in footItems)
            {
                fl.Location = new Point(fx, fy);
                fx += fl.PreferredWidth + 6;
            }
        }

        private void AppendLog(string msg)
        {
            _logHistory.AppendLine("[" + DateTime.Now.ToString("HH:mm:ss") + "] " + msg);
        }

        private void UpdateProgress(int current, int total, string text)
        {
            if (this.InvokeRequired)
            {
                this.BeginInvoke(new Action<int, int, string>(UpdateProgress), current, total, text);
                return;
            }
            _progress.SetProgress(current, total);
            _statusLbl.Text = text;
            _statusLbl.ForeColor = TextPrimary;
        }

        private void OnPlayClick(object sender, EventArgs e)
        {
            if (_isRunning) return;

            while (SyncEngine.IsOfficialLauncherRunning())
            {
                DialogResult dr = MessageBox.Show(
                    "공식 마인크래프트 런처가 실행 중입니다.\n프로필이 정상 등록되려면 공식 런처를 먼저 닫아주세요.\n\n닫으신 후 [다시 시도]를 누르세요.",
                    _manifest.appName, MessageBoxButtons.RetryCancel, MessageBoxIcon.Warning);
                if (dr == DialogResult.Cancel) return;
            }

            _isRunning = true;
            _playBtn.Busy = true;
            _playBtn.Text = "동기화 중...";
            string shaderId = GetSelectedShaderId();
            string textureId = _texBar != null ? _texBar.SelectedId : "default";
            int ramGb = _ramBar.SelectedRamGb;

            Thread t = new Thread(delegate()
            {
                try
                {
                    // Always check remote manifest fresh before syncing
                    PackManifest latestManifest = ManifestLoader.Load(AppendLog);
                    if (latestManifest != null) _manifest = latestManifest;

                    SyncEngine.RunSync(_manifest, shaderId, textureId, ramGb, AppendLog, UpdateProgress);
                    bool launched = SyncEngine.LaunchOfficialMinecraft(AppendLog);

                    this.BeginInvoke(new Action(delegate()
                    {
                        ResourcePackOption appliedTex = SyncEngine.FindOptionalResourcePack(_manifest.optionalResourcePacks, textureId);
                        PopulateTextureBar(appliedTex != null ? appliedTex.id : "default");
                        RefreshManifestDisplay(_manifest.packVersion);
                        _playBtn.Busy = false;
                        _playBtn.Text = "업데이트 및 게임 시작";
                        _isRunning = false;
                        string doneMsg = launched
                            ? "설치가 완료되어 공식 마인크래프트 런처를 실행했습니다.\n\n왼쪽 아래에서 [" + _manifest.profileName + "] 프로필을 선택해 플레이하세요."
                            : "설치가 완료되었습니다. 공식 마인크래프트 런처를 켜서 [" + _manifest.profileName + "] 프로필로 실행해 주세요.";
                        MessageBox.Show(this, doneMsg, _manifest.appName, MessageBoxButtons.OK, MessageBoxIcon.Information);
                    }));
                }
                catch (Exception ex)
                {
                    AppendLog("[오류] " + ex.Message);
                    this.BeginInvoke(new Action(delegate()
                    {
                        _statusLbl.Text = "오류 발생 · 하단 '실행 로그'에서 확인하세요";
                        _statusLbl.ForeColor = Color.FromArgb(248, 113, 113);
                        _playBtn.Busy = false;
                        _playBtn.Text = "업데이트 및 게임 시작";
                        _isRunning = false;
                        MessageBox.Show(this, "설치 중 오류가 발생했습니다:\n" + ex.Message, _manifest.appName, MessageBoxButtons.OK, MessageBoxIcon.Error);
                    }));
                }
            });
            t.IsBackground = true;
            t.Start();
        }

        private void OnOpenFolderClick(object sender, EventArgs e)
        {
            string dir = SyncEngine.GetGameDir(_manifest);
            Directory.CreateDirectory(dir);
            Process.Start("explorer.exe", dir);
        }

        private void OnShowPatchNotesClick(object sender, EventArgs e)
        {
            using (Form dlg = CreatePatchNotesForm())
                dlg.ShowDialog(this);
        }

        private void OnShowModsClick(object sender, EventArgs e)
        {
            using (Form dlg = CreateModsGuideForm())
                dlg.ShowDialog(this);
        }

        private void OnShowLogClick(object sender, EventArgs e)
        {
            ShowTextSheet("실행 로그", _logHistory.ToString());
        }

        public Form CreatePatchNotesForm()
        {
            UserSettings us = SyncEngine.LoadUserSettings(_manifest);
            string installedVer = string.IsNullOrEmpty(us.lastSyncedVersion) ? "미설치" : ("v" + us.lastSyncedVersion);
            bool upToDate = string.Equals(us.lastSyncedVersion, _manifest.packVersion, StringComparison.OrdinalIgnoreCase);
            string sub = string.Format("최신 v{0}  ·  내 PC {1}  ({2})",
                _manifest.packVersion, installedVer, upToDate ? "최신 상태" : "업데이트 가능");

            Form dlg = CreateBaseSheet("패치노트", sub, 560, 600);
            Panel scroll = (Panel)dlg.Tag;
            int timelineX = 12;
            int cardX = 32;
            int cardW = 460;
            int y = 6;

            if (_manifest.patchNotes != null && _manifest.patchNotes.Count > 0)
            {
                // Draw subtle continuous vertical timeline on scroll panel
                List<int> dotYs = new List<int>();
                List<bool> dotLatest = new List<bool>();

                for (int i = 0; i < _manifest.patchNotes.Count; i++)
                {
                    PatchNoteEntry pn = _manifest.patchNotes[i];
                    bool isLatest = (i == 0);
                    Panel card = CreateRoundedCard(cardW, y);
                    card.Location = new Point(cardX, y);
                    dotYs.Add(y + 23);
                    dotLatest.Add(isLatest);

                    int cy = 16;

                    // Version pill (custom rounded painted label)
                    Panel verPill = CreatePillBadge("v" + pn.version + (isLatest ? "  LATEST" : ""),
                        isLatest ? Color.FromArgb(28, 27, 25) : Color.FromArgb(238, 236, 229),
                        isLatest ? Color.FromArgb(250, 249, 245) : Color.FromArgb(88, 85, 78),
                        16, cy);
                    card.Controls.Add(verPill);

                    Label dateLbl = new Label();
                    dateLbl.UseMnemonic = false;
                    dateLbl.Text = pn.date ?? "";
                    dateLbl.Font = new Font("Segoe UI", 8.2f);
                    dateLbl.ForeColor = TextMuted;
                    dateLbl.AutoSize = true;
                    dateLbl.Location = new Point(cardW - 18 - TextRenderer.MeasureText(dateLbl.Text, dateLbl.Font).Width + 4, cy + 2);
                    card.Controls.Add(dateLbl);

                    cy += 28;
                    Label titleLbl = new Label();
                    titleLbl.UseMnemonic = false;
                    titleLbl.Text = pn.title ?? "";
                    titleLbl.Font = new Font("맑은 고딕", 10.6f, FontStyle.Bold);
                    titleLbl.ForeColor = TextPrimary;
                    titleLbl.Location = new Point(16, cy);
                    titleLbl.MaximumSize = new Size(cardW - 32, 0);
                    titleLbl.AutoSize = true;
                    card.Controls.Add(titleLbl);
                    cy += titleLbl.PreferredHeight + 12;

                    // Hairline divider inside card
                    Panel divider = new Panel();
                    divider.Location = new Point(16, cy);
                    divider.Size = new Size(cardW - 32, 1);
                    divider.BackColor = Color.FromArgb(240, 238, 232);
                    card.Controls.Add(divider);
                    cy += 12;

                    if (pn.items != null)
                    {
                        foreach (string rawItem in pn.items)
                        {
                            string tagText = null;
                            string bodyText = rawItem;
                            if (rawItem.StartsWith("["))
                            {
                                int closeIdx = rawItem.IndexOf(']');
                                if (closeIdx > 1 && closeIdx < 16)
                                {
                                    tagText = rawItem.Substring(1, closeIdx - 1).Trim();
                                    bodyText = rawItem.Substring(closeIdx + 1).Trim();
                                }
                            }

                            int textX = 16;
                            if (!string.IsNullOrEmpty(tagText))
                            {
                                Color bgC, fgC;
                                GetTagColors(tagText, out bgC, out fgC);
                                Panel tagBadge = CreatePillBadge(tagText, bgC, fgC, 16, cy - 1);
                                card.Controls.Add(tagBadge);
                                textX = 16 + tagBadge.Width + 8;
                            }

                            Label itemLbl = new Label();
                            itemLbl.UseMnemonic = false;
                            itemLbl.Text = bodyText;
                            itemLbl.Font = new Font("맑은 고딕", 8.5f);
                            itemLbl.ForeColor = Color.FromArgb(62, 60, 56);
                            itemLbl.Location = new Point(textX, cy);
                            itemLbl.MaximumSize = new Size(cardW - textX - 16, 0);
                            itemLbl.AutoSize = true;
                            card.Controls.Add(itemLbl);
                            cy += Math.Max(22, itemLbl.PreferredHeight + 9);
                        }
                    }

                    card.Height = cy + 8;
                    scroll.Controls.Add(card);
                    y += card.Height + 14;
                }

                // Bottom padding spacer
                Panel spacer = new Panel();
                spacer.Location = new Point(0, y);
                spacer.Size = new Size(10, 12);
                spacer.BackColor = Color.Transparent;
                scroll.Controls.Add(spacer);

                scroll.Paint += delegate(object s, PaintEventArgs pe)
                {
                    Graphics g = pe.Graphics;
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    int scrollY = scroll.AutoScrollPosition.Y;
                    if (dotYs.Count >= 2)
                    {
                        using (Pen lp = new Pen(Color.FromArgb(218, 214, 205), 1.5f))
                            g.DrawLine(lp, timelineX, dotYs[0] + scrollY, timelineX, dotYs[dotYs.Count - 1] + scrollY);
                    }
                    for (int k = 0; k < dotYs.Count; k++)
                    {
                        int dy = dotYs[k] + scrollY;
                        if (dotLatest[k])
                        {
                            using (SolidBrush halo = new SolidBrush(Color.FromArgb(216, 229, 217)))
                                g.FillEllipse(halo, timelineX - 7, dy - 7, 14, 14);
                            using (SolidBrush dot = new SolidBrush(Color.FromArgb(77, 124, 82)))
                                g.FillEllipse(dot, timelineX - 4, dy - 4, 8, 8);
                        }
                        else
                        {
                            using (SolidBrush fill = new SolidBrush(BgCanvas))
                                g.FillEllipse(fill, timelineX - 4, dy - 4, 8, 8);
                            using (Pen ring = new Pen(Color.FromArgb(172, 168, 159), 1.6f))
                                g.DrawEllipse(ring, timelineX - 4, dy - 4, 8, 8);
                        }
                    }
                };
                scroll.Scroll += delegate { scroll.Invalidate(); };
                scroll.MouseWheel += delegate { scroll.Invalidate(); };
            }
            return dlg;
        }

        public Form CreateModsGuideForm()
        {
            int featuredCount = 0;
            int libCount = 0;
            string[] catOrder = new string[]
            {
                "농사 · 계절 · 낚시",
                "야생동물 · 교감 · 목축",
                "기지방어 · 습격",
                "무기 · RPG · 미니맵",
                "관절 · 전투 · 모션",
                "편의 · 최적화"
            };
            string[] shortLabels = new string[] { "전체", "농사·낚시", "동물·교감", "기지방어", "무기·RPG", "모션", "편의" };

            foreach (FileItem fi in _manifest.mods)
            {
                if (string.IsNullOrEmpty(fi.category) || fi.category == "기반 라이브러리") libCount++;
                else featuredCount++;
            }

            Form dlg = CreateBaseSheet("모드 안내",
                string.Format("주요 모드 {0}개 · 항목을 클릭하면 단축키와 간단 사용법을 볼 수 있습니다", featuredCount),
                580, 620);
            Panel scroll = (Panel)dlg.Tag;

            // Reposition scroll panel down to make room for Search Bar + Category Filter Pills
            int pad = 24;
            int contentW = 580 - pad * 2;

            // Search box wrapper (rounded white card with placeholder & clear button)
            Panel searchWrap = CreateRoundedCard(contentW, 84);
            searchWrap.Location = new Point(pad, 84);
            searchWrap.Size = new Size(contentW, 38);
            dlg.Controls.Add(searchWrap);

            Label searchIcon = new Label();
            searchIcon.Text = "검색";
            searchIcon.Font = new Font("맑은 고딕", 8f, FontStyle.Bold);
            searchIcon.ForeColor = TextMuted;
            searchIcon.BackColor = Color.White;
            searchIcon.Location = new Point(14, 11);
            searchIcon.AutoSize = true;
            searchWrap.Controls.Add(searchIcon);

            TextBox searchBox = new TextBox();
            searchBox.BorderStyle = BorderStyle.None;
            searchBox.BackColor = Color.White;
            searchBox.ForeColor = TextPrimary;
            searchBox.Font = new Font("맑은 고딕", 9f);
            searchBox.Location = new Point(50, 10);
            searchBox.Size = new Size(contentW - 84, 20);
            searchWrap.Controls.Add(searchBox);

            Label placeholderLbl = new Label();
            placeholderLbl.Text = "모드 이름, 단축키, 키워드 검색 (예: 낚시, 힐러, 지도, 경비병)";
            placeholderLbl.Font = new Font("맑은 고딕", 8.5f);
            placeholderLbl.ForeColor = Color.FromArgb(172, 168, 159);
            placeholderLbl.BackColor = Color.White;
            placeholderLbl.Location = new Point(50, 10);
            placeholderLbl.AutoSize = true;
            placeholderLbl.Cursor = Cursors.IBeam;
            placeholderLbl.Click += delegate { searchBox.Focus(); };
            searchWrap.Controls.Add(placeholderLbl);
            placeholderLbl.BringToFront();

            Label clearSearch = new Label();
            clearSearch.Text = "×";
            clearSearch.Font = new Font("Segoe UI", 11f);
            clearSearch.ForeColor = TextMuted;
            clearSearch.BackColor = Color.White;
            clearSearch.Location = new Point(contentW - 28, 7);
            clearSearch.Size = new Size(22, 24);
            clearSearch.TextAlign = ContentAlignment.MiddleCenter;
            clearSearch.Cursor = Cursors.Hand;
            clearSearch.Visible = false;
            clearSearch.Click += delegate { searchBox.Text = ""; searchBox.Focus(); };
            clearSearch.MouseEnter += delegate { clearSearch.ForeColor = TextPrimary; };
            clearSearch.MouseLeave += delegate { clearSearch.ForeColor = TextMuted; };
            searchWrap.Controls.Add(clearSearch);

            // Category Filter Pill Row
            FlowLayoutPanel chipBar = new FlowLayoutPanel();
            chipBar.Location = new Point(pad, 130);
            chipBar.Size = new Size(contentW, 32);
            chipBar.BackColor = BgCanvas;
            chipBar.WrapContents = false;
            chipBar.Padding = new Padding(0);
            dlg.Controls.Add(chipBar);

            scroll.Location = new Point(pad, 170);
            scroll.Size = new Size(contentW, 620 - 190);

            string activeCategory = "전체";
            List<Panel> chipPanels = new List<Panel>();

            Action renderList = null;
            renderList = delegate()
            {
                scroll.SuspendLayout();
                scroll.Controls.Clear();
                scroll.AutoScrollPosition = new Point(0, 0);

                string q = (searchBox.Text ?? "").Trim();
                int cardW = contentW - 22;
                int y = 0;

                Dictionary<string, List<FileItem>> grouped = new Dictionary<string, List<FileItem>>();
                foreach (string c in catOrder) grouped[c] = new List<FileItem>();

                foreach (FileItem fi in _manifest.mods)
                {
                    string cat = string.IsNullOrEmpty(fi.category) ? "기반 라이브러리" : fi.category;
                    if (cat == "기반 라이브러리") continue;
                    if (activeCategory != "전체" && cat != activeCategory) continue;
                    if (!string.IsNullOrEmpty(q))
                    {
                        bool match = (!string.IsNullOrEmpty(fi.name) && fi.name.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0)
                                  || (!string.IsNullOrEmpty(fi.desc) && fi.desc.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0)
                                  || (cat.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0);
                        if (!match) continue;
                    }
                    if (!grouped.ContainsKey(cat)) grouped[cat] = new List<FileItem>();
                    grouped[cat].Add(fi);
                }

                int shownCount = 0;
                foreach (KeyValuePair<string, List<FileItem>> kv in grouped)
                {
                    if (kv.Value.Count == 0) continue;
                    Panel card = CreateRoundedCard(cardW, y);
                    int cy = 14;

                    Color cBg, cFg;
                    GetCategoryColors(kv.Key, out cBg, out cFg);
                    Panel catBadge = CreatePillBadge(kv.Key + " · " + kv.Value.Count, cBg, cFg, 16, cy);
                    card.Controls.Add(catBadge);
                    cy += 30;

                    for (int idx = 0; idx < kv.Value.Count; idx++)
                    {
                        FileItem fi = kv.Value[idx];
                        shownCount++;

                        if (idx > 0)
                        {
                            Panel sep = new Panel();
                            sep.Location = new Point(16, cy);
                            sep.Size = new Size(cardW - 32, 1);
                            sep.BackColor = Color.FromArgb(242, 240, 234);
                            card.Controls.Add(sep);
                            cy += 4;
                        }

                        // Clickable hoverable mod row
                        Panel row = new Panel();
                        row.Location = new Point(8, cy);
                        row.Size = new Size(cardW - 16, 48);
                        row.BackColor = Color.Transparent;
                        row.Cursor = Cursors.Hand;
                        bool rowHover = false;

                        Label nameLbl = new Label();
                        nameLbl.UseMnemonic = false;
                        nameLbl.Text = !string.IsNullOrEmpty(fi.name) ? fi.name : fi.file;
                        nameLbl.Font = new Font("맑은 고딕", 9.1f, FontStyle.Bold);
                        nameLbl.ForeColor = TextPrimary;
                        nameLbl.BackColor = Color.Transparent;
                        nameLbl.Location = new Point(10, 7);
                        nameLbl.MaximumSize = new Size(cardW - 140, 0);
                        nameLbl.AutoSize = true;
                        nameLbl.Cursor = Cursors.Hand;
                        row.Controls.Add(nameLbl);

                        // Optional inline compact key preview badge next to mod name
                        Panel miniKey = null;
                        if (fi.keys != null && fi.keys.Count > 0)
                        {
                            string firstKey = fi.keys[0];
                            int bar = firstKey.IndexOf('|');
                            if (bar > 0) firstKey = firstKey.Substring(0, bar).Trim();
                            if (firstKey.Length <= 16 && firstKey != "자동 적용")
                            {
                                miniKey = CreateMiniKeyPreview(firstKey, 10 + nameLbl.PreferredWidth + 8, 7);
                                miniKey.Cursor = Cursors.Hand;
                                row.Controls.Add(miniKey);
                            }
                        }

                        int ry = 7 + nameLbl.PreferredHeight + 2;
                        Label descLbl = null;
                        if (!string.IsNullOrEmpty(fi.desc))
                        {
                            descLbl = new Label();
                            descLbl.UseMnemonic = false;
                            descLbl.Text = fi.desc;
                            descLbl.Font = new Font("맑은 고딕", 8.2f);
                            descLbl.ForeColor = Color.FromArgb(108, 104, 96);
                            descLbl.BackColor = Color.Transparent;
                            descLbl.Location = new Point(10, ry);
                            descLbl.MaximumSize = new Size(cardW - 56, 0);
                            descLbl.AutoSize = true;
                            descLbl.Cursor = Cursors.Hand;
                            row.Controls.Add(descLbl);
                            ry += descLbl.PreferredHeight + 7;
                        }
                        else ry += 6;

                        row.Height = ry;

                        Label chev = new Label();
                        chev.Text = "›";
                        chev.Font = new Font("Segoe UI", 13f, FontStyle.Regular);
                        chev.ForeColor = Color.FromArgb(182, 178, 169);
                        chev.BackColor = Color.Transparent;
                        chev.AutoSize = true;
                        chev.Location = new Point(row.Width - 22, (row.Height - 24) / 2);
                        chev.Cursor = Cursors.Hand;
                        row.Controls.Add(chev);

                        row.Paint += delegate(object s, PaintEventArgs pe)
                        {
                            if (rowHover)
                            {
                                pe.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                                RectangleF rr = new RectangleF(0, 0, row.Width - 1f, row.Height - 1f);
                                using (GraphicsPath gp = Gfx.RoundedRect(rr, 7f))
                                using (SolidBrush br = new SolidBrush(Color.FromArgb(247, 245, 240)))
                                    pe.Graphics.FillPath(br, gp);
                            }
                        };

                        FileItem capturedMod = fi;
                        EventHandler openDetail = delegate
                        {
                            using (Form detail = CreateModDetailForm(capturedMod))
                                detail.ShowDialog(dlg);
                        };
                        EventHandler onEnter = delegate { rowHover = true; chev.ForeColor = TextPrimary; row.Invalidate(); };
                        EventHandler onLeave = delegate { rowHover = false; chev.ForeColor = Color.FromArgb(182, 178, 169); row.Invalidate(); };

                        row.Click += openDetail; row.MouseEnter += onEnter; row.MouseLeave += onLeave;
                        nameLbl.Click += openDetail; nameLbl.MouseEnter += onEnter; nameLbl.MouseLeave += onLeave;
                        chev.Click += openDetail; chev.MouseEnter += onEnter; chev.MouseLeave += onLeave;
                        if (descLbl != null) { descLbl.Click += openDetail; descLbl.MouseEnter += onEnter; descLbl.MouseLeave += onLeave; }
                        if (miniKey != null) { miniKey.Click += openDetail; miniKey.MouseEnter += onEnter; miniKey.MouseLeave += onLeave; }

                        card.Controls.Add(row);
                        cy += row.Height + 4;
                    }

                    card.Height = cy + 6;
                    scroll.Controls.Add(card);
                    y += card.Height + 12;
                }

                if (shownCount == 0)
                {
                    Label empty = new Label();
                    empty.Text = "검색 결과가 없습니다.";
                    empty.Font = new Font("맑은 고딕", 9.5f);
                    empty.ForeColor = TextMuted;
                    empty.Location = new Point(8, 24);
                    empty.AutoSize = true;
                    scroll.Controls.Add(empty);
                }
                else if (activeCategory == "전체" && string.IsNullOrEmpty(q) && libCount > 0)
                {
                    Panel libCard = CreateRoundedCard(cardW, y);
                    Label libLbl = new Label();
                    libLbl.UseMnemonic = false;
                    libLbl.Text = "필수 기반 라이브러리 " + libCount + "개 자동 포함 (Fabric API · Spell Engine · GeckoLib · Kotlin 등)";
                    libLbl.Font = new Font("맑은 고딕", 8.1f);
                    libLbl.ForeColor = TextMuted;
                    libLbl.Location = new Point(16, 13);
                    libLbl.MaximumSize = new Size(cardW - 32, 0);
                    libLbl.AutoSize = true;
                    libCard.Controls.Add(libLbl);
                    libCard.Height = libLbl.PreferredHeight + 26;
                    scroll.Controls.Add(libCard);
                    y += libCard.Height + 12;
                }

                scroll.ResumeLayout(true);
            };

            Action refreshChips = delegate()
            {
                foreach (Panel cp in chipPanels) cp.Invalidate();
            };

            for (int i = 0; i < shortLabels.Length; i++)
            {
                string fullCat = (i == 0) ? "전체" : catOrder[i - 1];
                string lblText = shortLabels[i];
                Size measured = TextRenderer.MeasureText(lblText, new Font("맑은 고딕", 8.2f, FontStyle.Bold));
                Panel chip = new Panel();
                chip.Size = new Size(measured.Width + 14, 26);
                chip.Margin = new Padding(0, 2, 5, 0);
                chip.Cursor = Cursors.Hand;
                chip.BackColor = Color.Transparent;
                chip.Tag = fullCat;
                chip.Paint += delegate(object s, PaintEventArgs pe)
                {
                    bool act = (activeCategory == fullCat);
                    Graphics g = pe.Graphics;
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
                    RectangleF r = new RectangleF(0.5f, 0.5f, chip.Width - 1.5f, chip.Height - 1.5f);
                    using (GraphicsPath gp = Gfx.RoundedRect(r, 12f))
                    {
                        using (SolidBrush br = new SolidBrush(act ? Color.FromArgb(28, 27, 25) : Color.FromArgb(236, 234, 227)))
                            g.FillPath(br, gp);
                    }
                    using (Font f = new Font("맑은 고딕", 8.1f, act ? FontStyle.Bold : FontStyle.Regular))
                    using (SolidBrush tb = new SolidBrush(act ? Color.FromArgb(250, 249, 245) : Color.FromArgb(92, 88, 81)))
                    {
                        SizeF sz = g.MeasureString(lblText, f);
                        g.DrawString(lblText, f, tb, (chip.Width - sz.Width) / 2f, (chip.Height - sz.Height) / 2f);
                    }
                };
                chip.Click += delegate
                {
                    activeCategory = fullCat;
                    refreshChips();
                    renderList();
                };
                chipPanels.Add(chip);
                chipBar.Controls.Add(chip);
            }

            searchBox.TextChanged += delegate
            {
                bool hasTxt = !string.IsNullOrEmpty(searchBox.Text);
                placeholderLbl.Visible = !hasTxt;
                clearSearch.Visible = hasTxt;
                renderList();
            };
            renderList();
            return dlg;
        }

        private Panel CreateMiniKeyPreview(string keyText, int x, int y)
        {
            Font f = new Font("맑은 고딕", 7.2f, FontStyle.Bold);
            Size measured = TextRenderer.MeasureText(keyText, f);
            Panel p = new Panel();
            p.Location = new Point(x, y);
            p.Size = new Size(measured.Width + 10, 18);
            p.BackColor = Color.Transparent;
            p.Paint += delegate(object s, PaintEventArgs pe)
            {
                Graphics g = pe.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
                RectangleF r = new RectangleF(0.5f, 0.5f, p.Width - 1.5f, p.Height - 1.5f);
                using (GraphicsPath gp = Gfx.RoundedRect(r, 4.5f))
                {
                    using (SolidBrush br = new SolidBrush(Color.FromArgb(244, 242, 236))) g.FillPath(br, gp);
                    using (Pen pen = new Pen(Color.FromArgb(222, 218, 210), 1f)) g.DrawPath(pen, gp);
                }
                using (SolidBrush tb = new SolidBrush(Color.FromArgb(88, 84, 76)))
                {
                    SizeF sz = g.MeasureString(keyText, f);
                    g.DrawString(keyText, f, tb, (p.Width - sz.Width) / 2f, (p.Height - sz.Height) / 2f);
                }
            };
            return p;
        }

        public Form CreateModDetailForm(FileItem fi)
        {
            int w = 480;
            int pad = 24;
            int cardW = w - pad * 2;
            string modName = !string.IsNullOrEmpty(fi.name) ? fi.name : fi.file;
            string modCat = !string.IsNullOrEmpty(fi.category) ? fi.category : "모드";

            Form dlg = new Form();
            dlg.Text = modName;
            dlg.AutoScaleMode = AutoScaleMode.None;
            dlg.FormBorderStyle = FormBorderStyle.None;
            dlg.StartPosition = FormStartPosition.CenterParent;
            dlg.BackColor = BgCanvas;
            dlg.ForeColor = TextPrimary;
            dlg.Font = new Font("맑은 고딕", 9f);
            dlg.KeyPreview = true;
            dlg.KeyDown += delegate(object s, KeyEventArgs ke) { if (ke.KeyCode == Keys.Escape) dlg.Close(); };

            dlg.HandleCreated += delegate
            {
                try
                {
                    int pref = 2; DwmSetWindowAttribute(dlg.Handle, 33, ref pref, sizeof(int));
                    int dark = 0; DwmSetWindowAttribute(dlg.Handle, 20, ref dark, sizeof(int));
                }
                catch { }
            };
            dlg.Paint += delegate(object s, PaintEventArgs pe)
            {
                using (Pen p = new Pen(BorderSubtle, 1f)) pe.Graphics.DrawRectangle(p, 0, 0, dlg.Width - 1, dlg.Height - 1);
            };
            MouseEventHandler drag = delegate(object s, MouseEventArgs me)
            {
                if (me.Button == MouseButtons.Left) { ReleaseCapture(); SendMessage(dlg.Handle, 0xA1, 0x2, 0); }
            };
            dlg.MouseDown += drag;

            // Close button
            Label xBtn = CreateWinBtn("×", w - 40, 14);
            xBtn.Click += delegate { dlg.Close(); };
            dlg.Controls.Add(xBtn);

            // Header: Category Pill + Mod Name + 1-line summary
            int y = 22;
            Color cBg, cFg;
            GetCategoryColors(modCat, out cBg, out cFg);
            Panel catBadge = CreatePillBadge(modCat, cBg, cFg, pad, y);
            dlg.Controls.Add(catBadge);
            y += 28;

            Label titleLbl = new Label();
            titleLbl.UseMnemonic = false;
            titleLbl.Text = modName;
            titleLbl.Font = new Font("맑은 고딕", 14f, FontStyle.Bold);
            titleLbl.ForeColor = TextPrimary;
            titleLbl.Location = new Point(pad, y);
            titleLbl.MaximumSize = new Size(cardW - 10, 0);
            titleLbl.AutoSize = true;
            titleLbl.MouseDown += drag;
            dlg.Controls.Add(titleLbl);
            y += titleLbl.PreferredHeight + 5;

            if (!string.IsNullOrEmpty(fi.desc))
            {
                Label descLbl = new Label();
                descLbl.UseMnemonic = false;
                descLbl.Text = fi.desc;
                descLbl.Font = new Font("맑은 고딕", 8.6f);
                descLbl.ForeColor = TextMuted;
                descLbl.Location = new Point(pad, y);
                descLbl.MaximumSize = new Size(cardW, 0);
                descLbl.AutoSize = true;
                descLbl.MouseDown += drag;
                dlg.Controls.Add(descLbl);
                y += descLbl.PreferredHeight + 16;
            }
            else y += 12;

            // KEYS Card
            if (fi.keys != null && fi.keys.Count > 0)
            {
                Panel keyCard = CreateRoundedCard(cardW, y);
                keyCard.Location = new Point(pad, y);
                int cy = 14;

                Label kHead = new Label();
                kHead.Text = "단축키 · 조작";
                kHead.Font = new Font("맑은 고딕", 8.5f, FontStyle.Bold);
                kHead.ForeColor = TextMuted;
                kHead.Location = new Point(16, cy);
                kHead.AutoSize = true;
                keyCard.Controls.Add(kHead);
                cy += 24;

                foreach (string entry in fi.keys)
                {
                    string keyName = entry;
                    string keyDesc = "";
                    int bar = entry.IndexOf('|');
                    if (bar > 0)
                    {
                        keyName = entry.Substring(0, bar).Trim();
                        keyDesc = entry.Substring(bar + 1).Trim();
                    }

                    Panel cap = CreateKeycapBadge(keyName, 16, cy);
                    keyCard.Controls.Add(cap);

                    if (!string.IsNullOrEmpty(keyDesc))
                    {
                        Label kd = new Label();
                        kd.UseMnemonic = false;
                        kd.Text = keyDesc;
                        kd.Font = new Font("맑은 고딕", 8.5f);
                        kd.ForeColor = Color.FromArgb(62, 60, 56);
                        int kx = 16 + cap.Width + 10;
                        if (kx > cardW - 110)
                        {
                            // Long command keycap: place description neatly below
                            kd.Location = new Point(18, cy + cap.Height + 4);
                            kd.MaximumSize = new Size(cardW - 36, 0);
                            kd.AutoSize = true;
                            keyCard.Controls.Add(kd);
                            cy += cap.Height + kd.PreferredHeight + 12;
                        }
                        else
                        {
                            kd.Location = new Point(kx, cy + 3);
                            kd.MaximumSize = new Size(cardW - kx - 16, 0);
                            kd.AutoSize = true;
                            keyCard.Controls.Add(kd);
                            cy += Math.Max(cap.Height + 8, kd.PreferredHeight + 10);
                        }
                    }
                    else cy += cap.Height + 8;
                }

                keyCard.Height = cy + 8;
                dlg.Controls.Add(keyCard);
                y += keyCard.Height + 12;
            }

            // HOW TO USE Card
            if (fi.guide != null && fi.guide.Count > 0)
            {
                Panel guideCard = CreateRoundedCard(cardW, y);
                guideCard.Location = new Point(pad, y);
                int cy = 14;

                Label gHead = new Label();
                gHead.Text = "간단 사용법";
                gHead.Font = new Font("맑은 고딕", 8.5f, FontStyle.Bold);
                gHead.ForeColor = TextMuted;
                gHead.Location = new Point(16, cy);
                gHead.AutoSize = true;
                guideCard.Controls.Add(gHead);
                cy += 24;

                for (int i = 0; i < fi.guide.Count; i++)
                {
                    string num = (i + 1).ToString();
                    Panel numDot = CreateStepDot(num, 16, cy + 1);
                    guideCard.Controls.Add(numDot);

                    Label gl = new Label();
                    gl.UseMnemonic = false;
                    gl.Text = fi.guide[i];
                    gl.Font = new Font("맑은 고딕", 8.6f);
                    gl.ForeColor = Color.FromArgb(52, 50, 46);
                    gl.Location = new Point(42, cy);
                    gl.MaximumSize = new Size(cardW - 58, 0);
                    gl.AutoSize = true;
                    guideCard.Controls.Add(gl);
                    cy += Math.Max(22, gl.PreferredHeight + 9);
                }

                guideCard.Height = cy + 8;
                dlg.Controls.Add(guideCard);
                y += guideCard.Height + 14;
            }

            // Bottom subtle file name + Close button
            Label fileHint = new Label();
            fileHint.UseMnemonic = false;
            fileHint.Text = fi.file;
            fileHint.Font = new Font("Segoe UI", 7.8f);
            fileHint.ForeColor = Color.FromArgb(164, 160, 152);
            fileHint.Location = new Point(pad, y + 9);
            fileHint.MaximumSize = new Size(cardW - 96, 20);
            fileHint.AutoSize = true;
            dlg.Controls.Add(fileHint);

            Panel closePill = new Panel();
            closePill.Location = new Point(w - pad - 76, y);
            closePill.Size = new Size(76, 32);
            closePill.Cursor = Cursors.Hand;
            closePill.BackColor = Color.Transparent;
            bool closeHover = false;
            closePill.MouseEnter += delegate { closeHover = true; closePill.Invalidate(); };
            closePill.MouseLeave += delegate { closeHover = false; closePill.Invalidate(); };
            closePill.Click += delegate { dlg.Close(); };
            closePill.Paint += delegate(object s, PaintEventArgs pe)
            {
                Graphics g = pe.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
                RectangleF r = new RectangleF(0.5f, 0.5f, closePill.Width - 1.5f, closePill.Height - 1.5f);
                using (GraphicsPath gp = Gfx.RoundedRect(r, 8f))
                using (SolidBrush br = new SolidBrush(closeHover ? Color.FromArgb(48, 46, 42) : Color.FromArgb(28, 27, 25)))
                    g.FillPath(br, gp);
                using (Font f = new Font("맑은 고딕", 8.6f, FontStyle.Bold))
                using (SolidBrush tb = new SolidBrush(Color.FromArgb(250, 249, 245)))
                {
                    SizeF sz = g.MeasureString("닫기", f);
                    g.DrawString("닫기", f, tb, (closePill.Width - sz.Width) / 2f, (closePill.Height - sz.Height) / 2f);
                }
            };
            dlg.Controls.Add(closePill);

            dlg.ClientSize = new Size(w, y + 50);
            return dlg;
        }

        private Panel CreateKeycapBadge(string keyText, int x, int y)
        {
            Font f = new Font("맑은 고딕", 8f, FontStyle.Bold);
            Size measured = TextRenderer.MeasureText(keyText, f);
            Panel p = new Panel();
            p.Location = new Point(x, y);
            p.Size = new Size(Math.Max(26, measured.Width + 14), 23);
            p.BackColor = Color.Transparent;
            p.Paint += delegate(object s, PaintEventArgs pe)
            {
                Graphics g = pe.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
                // Subtle bottom shadow for tactile keycap feel
                RectangleF sh = new RectangleF(0.5f, 2f, p.Width - 1.5f, p.Height - 2.5f);
                using (GraphicsPath sp = Gfx.RoundedRect(sh, 5.5f))
                using (SolidBrush sb = new SolidBrush(Color.FromArgb(212, 208, 199)))
                    g.FillPath(sb, sp);
                RectangleF top = new RectangleF(0.5f, 0.5f, p.Width - 1.5f, p.Height - 3f);
                using (GraphicsPath tp = Gfx.RoundedRect(top, 5.5f))
                {
                    using (SolidBrush br = new SolidBrush(Color.FromArgb(247, 246, 242))) g.FillPath(br, tp);
                    using (Pen pen = new Pen(Color.FromArgb(216, 212, 204), 1f)) g.DrawPath(pen, tp);
                }
                using (SolidBrush tb = new SolidBrush(Color.FromArgb(28, 27, 25)))
                {
                    SizeF sz = g.MeasureString(keyText, f);
                    g.DrawString(keyText, f, tb, (p.Width - sz.Width) / 2f, (top.Height - sz.Height) / 2f + 0.5f);
                }
            };
            return p;
        }

        private Panel CreateStepDot(string num, int x, int y)
        {
            Panel p = new Panel();
            p.Location = new Point(x, y);
            p.Size = new Size(18, 18);
            p.BackColor = Color.Transparent;
            p.Paint += delegate(object s, PaintEventArgs pe)
            {
                Graphics g = pe.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
                using (SolidBrush br = new SolidBrush(Color.FromArgb(236, 234, 227)))
                    g.FillEllipse(br, 0, 0, 17, 17);
                using (Font f = new Font("Segoe UI", 7.5f, FontStyle.Bold))
                using (SolidBrush tb = new SolidBrush(Color.FromArgb(88, 85, 78)))
                {
                    SizeF sz = g.MeasureString(num, f);
                    g.DrawString(num, f, tb, (17f - sz.Width) / 2f, (17f - sz.Height) / 2f);
                }
            };
            return p;
        }

        private Panel CreatePillBadge(string text, Color bg, Color fg, int x, int y)
        {
            Font f = new Font("맑은 고딕", 8f, FontStyle.Bold);
            Size measured = TextRenderer.MeasureText(text, f);
            Panel p = new Panel();
            p.Location = new Point(x, y);
            p.Size = new Size(measured.Width + 10, Math.Max(21, measured.Height + 6));
            p.BackColor = Color.Transparent;
            p.Paint += delegate(object s, PaintEventArgs pe)
            {
                Graphics g = pe.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
                RectangleF r = new RectangleF(0, 0, p.Width - 1f, p.Height - 1f);
                using (GraphicsPath gp = Gfx.RoundedRect(r, 6f))
                using (SolidBrush br = new SolidBrush(bg))
                    g.FillPath(br, gp);
                using (SolidBrush tb = new SolidBrush(fg))
                using (StringFormat sf = new StringFormat())
                {
                    sf.Alignment = StringAlignment.Center;
                    sf.LineAlignment = StringAlignment.Center;
                    g.DrawString(text, f, tb, new RectangleF(0f, 0.5f, p.Width, p.Height), sf);
                }
            };
            p.Disposed += delegate { f.Dispose(); };
            return p;
        }

        private void GetTagColors(string tag, out Color bg, out Color fg)
        {
            if (tag.Contains("무기") || tag.Contains("직업") || tag.Contains("습격") || tag.Contains("방어"))
            { bg = Color.FromArgb(245, 232, 228); fg = Color.FromArgb(148, 66, 50); }
            else if (tag.Contains("동물") || tag.Contains("생활") || tag.Contains("교감") || tag.Contains("목축") || tag.Contains("자연") || tag.Contains("날씨"))
            { bg = Color.FromArgb(232, 242, 233); fg = Color.FromArgb(56, 102, 62); }
            else if (tag.Contains("지도") || tag.Contains("네트워크") || tag.Contains("셰이더") || tag.Contains("리소스팩") || tag.Contains("PBR"))
            { bg = Color.FromArgb(231, 238, 246); fg = Color.FromArgb(55, 88, 122); }
            else if (tag.Contains("모션") || tag.Contains("런처") || tag.Contains("한국어"))
            { bg = Color.FromArgb(243, 236, 224); fg = Color.FromArgb(128, 91, 46); }
            else
            { bg = Color.FromArgb(236, 234, 227); fg = Color.FromArgb(84, 81, 74); }
        }

        private void GetCategoryColors(string cat, out Color bg, out Color fg)
        {
            if (cat.Contains("농사")) { bg = Color.FromArgb(243, 236, 224); fg = Color.FromArgb(128, 91, 46); }
            else if (cat.Contains("동물")) { bg = Color.FromArgb(232, 242, 233); fg = Color.FromArgb(56, 102, 62); }
            else if (cat.Contains("기지")) { bg = Color.FromArgb(245, 232, 228); fg = Color.FromArgb(148, 66, 50); }
            else if (cat.Contains("무기")) { bg = Color.FromArgb(238, 233, 245); fg = Color.FromArgb(94, 68, 134); }
            else if (cat.Contains("모션")) { bg = Color.FromArgb(231, 238, 246); fg = Color.FromArgb(55, 88, 122); }
            else { bg = Color.FromArgb(236, 234, 227); fg = Color.FromArgb(84, 81, 74); }
        }

        private Form CreateBaseSheet(string heading, string subHeading, int width, int height)
        {
            Form dlg = new Form();
            dlg.Text = _manifest.appName + " · " + heading;
            dlg.AutoScaleMode = AutoScaleMode.None;
            dlg.FormBorderStyle = FormBorderStyle.None;
            dlg.ClientSize = new Size(width, height);
            dlg.StartPosition = FormStartPosition.CenterParent;
            dlg.BackColor = BgCanvas;
            dlg.ForeColor = TextPrimary;
            dlg.Font = new Font("맑은 고딕", 9f);
            dlg.KeyPreview = true;
            dlg.KeyDown += delegate(object s, KeyEventArgs ke) { if (ke.KeyCode == Keys.Escape) dlg.Close(); };

            dlg.HandleCreated += delegate
            {
                try
                {
                    int pref = 2; DwmSetWindowAttribute(dlg.Handle, 33, ref pref, sizeof(int));
                    int dark = 0; DwmSetWindowAttribute(dlg.Handle, 20, ref dark, sizeof(int));
                }
                catch { }
            };
            dlg.Paint += delegate(object s, PaintEventArgs pe)
            {
                using (Pen p = new Pen(BorderSubtle, 1f)) pe.Graphics.DrawRectangle(p, 0, 0, dlg.Width - 1, dlg.Height - 1);
                using (Pen d = new Pen(Color.FromArgb(232, 229, 222), 1f)) pe.Graphics.DrawLine(d, 24, 72, dlg.Width - 24, 72);
            };
            MouseEventHandler drag = delegate(object s, MouseEventArgs me)
            {
                if (me.Button == MouseButtons.Left) { ReleaseCapture(); SendMessage(dlg.Handle, 0xA1, 0x2, 0); }
            };
            dlg.MouseDown += drag;

            Label hLbl = new Label();
            hLbl.Text = heading;
            hLbl.Font = new Font("맑은 고딕", 13.5f, FontStyle.Bold);
            hLbl.ForeColor = TextPrimary;
            hLbl.Location = new Point(24, 18);
            hLbl.AutoSize = true;
            hLbl.MouseDown += drag;
            dlg.Controls.Add(hLbl);

            Label sLbl = new Label();
            sLbl.Text = subHeading;
            sLbl.Font = new Font("맑은 고딕", 8.3f);
            sLbl.ForeColor = TextMuted;
            sLbl.Location = new Point(25, 46);
            sLbl.AutoSize = true;
            sLbl.MouseDown += drag;
            dlg.Controls.Add(sLbl);

            Label xBtn = CreateWinBtn("×", width - 40, 14);
            xBtn.Click += delegate { dlg.Close(); };
            dlg.Controls.Add(xBtn);

            Panel scroll = new Panel();
            scroll.Location = new Point(24, 84);
            scroll.Size = new Size(width - 48, height - 104);
            scroll.BackColor = BgCanvas;
            scroll.AutoScroll = true;
            dlg.Controls.Add(scroll);
            dlg.Tag = scroll;
            dlg.Shown += delegate { scroll.Focus(); };
            return dlg;
        }

        private Panel CreateRoundedCard(int width, int y)
        {
            Panel card = new Panel();
            card.Location = new Point(0, y);
            card.Size = new Size(width, 60);
            card.BackColor = Color.Transparent;
            card.Paint += delegate(object s, PaintEventArgs pe)
            {
                pe.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                RectangleF r = new RectangleF(0.5f, 0.5f, card.Width - 1.5f, card.Height - 1.5f);
                using (GraphicsPath gp = Gfx.RoundedRect(r, 10f))
                {
                    using (SolidBrush br = new SolidBrush(Color.White)) pe.Graphics.FillPath(br, gp);
                    using (Pen pen = new Pen(Color.FromArgb(230, 227, 220), 1f)) pe.Graphics.DrawPath(pen, gp);
                }
            };
            return card;
        }

        private void ShowTextSheet(string title, string body)
        {
            using (Form dlg = CreateBaseSheet(title, "마크동아리 런처 v" + _manifest.packVersion, 480, 400))
            {
                Panel scroll = (Panel)dlg.Tag;
                TextBox tb = new TextBox();
                tb.Multiline = true;
                tb.ReadOnly = true;
                tb.ScrollBars = ScrollBars.Vertical;
                tb.Dock = DockStyle.Fill;
                tb.BackColor = Color.White;
                tb.ForeColor = TextPrimary;
                tb.BorderStyle = BorderStyle.FixedSingle;
                tb.Text = body;
                scroll.Controls.Add(tb);
                dlg.ShowDialog(this);
            }
        }
    }

    internal static class Program
    {
        [DllImport("user32.dll")]
        private static extern bool SetProcessDPIAware();

        [STAThread]
        private static int Main(string[] args)
        {
            ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072 | (SecurityProtocolType)12288;

            bool syncOnly = false;
            string cliShader = "reimagined";
            string cliTexture = "default";
            bool hasCliTexture = false;
            int cliRam = 6;
            string cliLogPath = null;
            string screenshotPath = null;
            string screenshotPatchPath = null;
            string screenshotModsPath = null;
            string screenshotDetailPath = null;

            foreach (string a in args)
            {
                if (a == "--sync-only") syncOnly = true;
                else if (a.StartsWith("--shader=")) cliShader = a.Substring("--shader=".Length);
                else if (a.StartsWith("--texture=")) { cliTexture = a.Substring("--texture=".Length); hasCliTexture = true; }
                else if (a.StartsWith("--ram=")) int.TryParse(a.Substring("--ram=".Length), out cliRam);
                else if (a.StartsWith("--log=")) cliLogPath = a.Substring("--log=".Length);
                else if (a.StartsWith("--screenshot=")) screenshotPath = a.Substring("--screenshot=".Length);
                else if (a.StartsWith("--screenshot-patch=")) screenshotPatchPath = a.Substring("--screenshot-patch=".Length);
                else if (a.StartsWith("--screenshot-mods=")) screenshotModsPath = a.Substring("--screenshot-mods=".Length);
                else if (a.StartsWith("--screenshot-detail=")) screenshotDetailPath = a.Substring("--screenshot-detail=".Length);
            }

            if (syncOnly)
            {
                StringBuilder sb = new StringBuilder();
                Action<string> log = delegate(string s) { sb.AppendLine(s); };
                try
                {
                    PackManifest m = ManifestLoader.Load(log);
                    if (!hasCliTexture)
                    {
                        UserSettings saved = SyncEngine.LoadUserSettings(m);
                        cliTexture = saved.selectedTextureId;
                    }
                    SyncEngine.RunSync(m, cliShader, cliTexture, cliRam, log, null);
                    sb.AppendLine("SYNC_ONLY_OK");
                    if (!string.IsNullOrEmpty(cliLogPath)) File.WriteAllText(cliLogPath, sb.ToString(), new UTF8Encoding(false));
                    return 0;
                }
                catch (Exception ex)
                {
                    sb.AppendLine("SYNC_ONLY_ERR: " + ex.ToString());
                    if (!string.IsNullOrEmpty(cliLogPath)) File.WriteAllText(cliLogPath, sb.ToString(), new UTF8Encoding(false));
                    return 1;
                }
            }

            try { SetProcessDPIAware(); } catch { }
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            try
            {
                PackManifest manifest = ManifestLoader.Load(null);
                MinimalLauncherForm form = new MinimalLauncherForm(manifest);
                if (hasCliTexture) form.SelectTexture(cliTexture);
                if (!string.IsNullOrEmpty(screenshotPath) || !string.IsNullOrEmpty(screenshotPatchPath) || !string.IsNullOrEmpty(screenshotModsPath) || !string.IsNullOrEmpty(screenshotDetailPath))
                {
                    form.Load += delegate
                    {
                        if (!string.IsNullOrEmpty(screenshotPath))
                        {
                            Bitmap bmp = new Bitmap(form.Width, form.Height);
                            form.DrawToBitmap(bmp, new Rectangle(0, 0, form.Width, form.Height));
                            bmp.Save(screenshotPath, System.Drawing.Imaging.ImageFormat.Png);
                            bmp.Dispose();
                        }
                        if (!string.IsNullOrEmpty(screenshotPatchPath))
                        {
                            Form pf = form.CreatePatchNotesForm();
                            pf.Show();
                            Bitmap bmp = new Bitmap(pf.Width, pf.Height);
                            pf.DrawToBitmap(bmp, new Rectangle(0, 0, pf.Width, pf.Height));
                            bmp.Save(screenshotPatchPath, System.Drawing.Imaging.ImageFormat.Png);
                            bmp.Dispose();
                            pf.Close();
                        }
                        if (!string.IsNullOrEmpty(screenshotModsPath))
                        {
                            Form mf = form.CreateModsGuideForm();
                            mf.Show();
                            Bitmap bmp = new Bitmap(mf.Width, mf.Height);
                            mf.DrawToBitmap(bmp, new Rectangle(0, 0, mf.Width, mf.Height));
                            bmp.Save(screenshotModsPath, System.Drawing.Imaging.ImageFormat.Png);
                            bmp.Dispose();
                            mf.Close();
                        }
                        if (!string.IsNullOrEmpty(screenshotDetailPath))
                        {
                            FileItem sample = null;
                            foreach (FileItem fi in manifest.mods)
                            {
                                if (fi.name != null && fi.name.Contains("Villager Guards")) { sample = fi; break; }
                            }
                            if (sample == null && manifest.mods.Count > 0) sample = manifest.mods[0];
                            Form df = form.CreateModDetailForm(sample);
                            df.Show();
                            Bitmap bmp = new Bitmap(df.Width, df.Height);
                            df.DrawToBitmap(bmp, new Rectangle(0, 0, df.Width, df.Height));
                            bmp.Save(screenshotDetailPath, System.Drawing.Imaging.ImageFormat.Png);
                            bmp.Dispose();
                            df.Close();
                        }
                        form.Close();
                    };
                }
                Application.Run(form);
                return 0;
            }
            catch (Exception ex)
            {
                MessageBox.Show("런처 초기화 실패:\n" + ex.Message, "마크동아리", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return 1;
            }
        }
    }
}
