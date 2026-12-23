using System;
using System.Collections;
using System.Linq;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.UI;

namespace Ro3Ios.Hooks
{
    public static class Auth
    {
        private static string ServerBase => Servers.WebBase;
        private const string PrefToken = "ro3ios_web_token";
        private const string PrefAccount = "ro3ios_web_account";
        private const string PrefServer = "ro3ios_web_server";
        private const string DefaultGatePublicKeyPem =
            "-----BEGIN RSA PUBLIC KEY-----\n" +
            "MIIBCgKCAQEA+fpznUoI8qW6Dw5LC24Y2Iu/2tzYMVQc34kKcdz5rWFopYHHlPHp\n" +
            "l+hePEQsw+TDbCy9uMl54jnIAURh8aIS2fG9uQMGTVINQxTBD3/yczHY7imEy8+t\n" +
            "KJ/AB7dY1LYj5X/Kh4sQmBsyxw3JE0ZHnmxG9cuQBn25fjO9nGDQblFeGe9MIORS\n" +
            "iFH2sWuLUvIcSj9I8eL/wtegdIuKJfQmhEf1GgS+iZRU+E0uUjcspkC+iuXd352y\n" +
            "VuWqBSSdZa2lygfgsu6XI1MWk4dsjvHUplcxYsPvQvHTpw208J2D6ceIg19cFcg8\n" +
            "4/Kd8WWfqCiiCIDy0kNV94fHAZUxHpREMQIDAQAB\n" +
            "-----END RSA PUBLIC KEY-----";

        private static bool _pending;
        private static volatile string _gateKeyPem = DefaultGatePublicKeyPem;
        private static string _gateKeyServerBase;

        public static string GetGatePublicKeyPem() => _gateKeyPem;

        [Serializable]
        private class LoginReq
        {
            public string username;
            public string password;
        }

        [Serializable]
        private class TwoFaReq
        {
            public string challenge;
            public string code;
        }

        [Serializable]
        private class LaunchCodeReq
        {
            public string token;
        }

        [Serializable]
        private class ApiData
        {
            public string token;
            public string account;
            public string challenge;
            public string launch_code;
        }

        [Serializable]
        private class ApiResponse
        {
            public int code = -1;
            public bool two_factor;
            public string msg;
            public string message;
            public ApiData data;

            public string ErrorText => !string.IsNullOrEmpty(msg) ? msg : message;
        }

        public static void StartSdkLogin(MonoBehaviour owner, string identity, string password, Action<bool, string> callback)
        {
            StartSdkLogin(owner, identity, password, (ok, tok, _) => callback?.Invoke(ok, tok));
        }

        public static void StartSdkLogin(MonoBehaviour owner, string identity, string password, Action<bool, string, long> callback)
        {
            if (_pending) return;
            if (owner == null || string.IsNullOrWhiteSpace(identity) || string.IsNullOrEmpty(password))
            {
                callback?.Invoke(false, null, 401);
                return;
            }
            _pending = true;
            owner.StartCoroutine(LoginFlow(identity.Trim(), password, callback));
        }

        private static IEnumerator LoginFlow(string identity, string password, Action<bool, string, long> callback)
        {
            bool finished = false;
            void Finish(bool ok, string token, long code)
            {
                if (finished) return;
                finished = true;
                _pending = false;
                callback?.Invoke(ok, token, code);
            }

            string webToken = null;
            string account = identity;

            string serverBase = ServerBase;
            if (!string.Equals(_gateKeyServerBase, serverBase, StringComparison.OrdinalIgnoreCase))
            {
                _gateKeyPem = DefaultGatePublicKeyPem;
                yield return FetchGateKey(serverBase);
            }

            // 1. Try saved launcher session first (only when issued by the same server)
            string savedServer = PlayerPrefs.GetString(PrefServer, "");
            string savedAcc = PlayerPrefs.GetString(PrefAccount, "");
            string savedTok = PlayerPrefs.GetString(PrefToken, "");
            if (string.Equals(savedServer, serverBase, StringComparison.OrdinalIgnoreCase) &&
                !string.IsNullOrEmpty(savedTok) &&
                string.Equals(savedAcc, identity, StringComparison.OrdinalIgnoreCase))
            {
                string cachedLaunch = null;
                int cachedCode = -1;
                string cachedMsg = null;
                yield return FetchLaunchCode(savedTok, (lc, c, m) => { cachedLaunch = lc; cachedCode = c; cachedMsg = m; });

                if (!string.IsNullOrEmpty(cachedLaunch))
                {
                    yield return ExchangeLaunchCode(savedAcc, cachedLaunch, Finish);
                    yield break;
                }
                if (cachedCode == 503 || (!string.IsNullOrEmpty(cachedMsg) && cachedMsg.IndexOf("mantenimiento", StringComparison.OrdinalIgnoreCase) >= 0))
                {
                    ShowNotice(cachedMsg ?? "El servidor está en mantenimiento. Inténtalo de nuevo más tarde.");
                    Finish(false, null, 503);
                    yield break;
                }
                if (cachedCode == 401)
                {
                    PlayerPrefs.DeleteKey(PrefToken);
                    PlayerPrefs.DeleteKey(PrefAccount);
                }
            }

            // 2. Authenticate with /api/auth/login
            ApiResponse loginRes = null;
            long loginHttp = 0;
            string loginJson = JsonUtility.ToJson(new LoginReq { username = identity, password = password });
            yield return PostJson(ServerBase + "/api/auth/login", loginJson, (http, body) =>
            {
                loginHttp = http;
                loginRes = Parse(body);
            });

            if (loginHttp == 404)
            {
                // Local/dev server without /api/auth: fall back directly to /sdk/login
                yield return ExchangeLaunchCode(identity, password, Finish);
                yield break;
            }

            if (loginRes == null)
            {
                ShowNotice("No se pudo conectar con " + ServerBase + ".");
                Finish(false, null, loginHttp == 503 ? 503 : 0);
                yield break;
            }

            if (loginRes.code == 0 && loginRes.data != null && !string.IsNullOrEmpty(loginRes.data.token))
            {
                webToken = loginRes.data.token;
                if (!string.IsNullOrEmpty(loginRes.data.account)) account = loginRes.data.account;
            }
            else if (loginRes.two_factor || loginRes.code == 202)
            {
                string challenge = loginRes.data?.challenge ?? "";
                Debug.Log("[Ro3Ios.Auth] 2FA challenge received for " + identity);
                bool verified = false;
                bool cancelled = false;

                var modal = TwoFaModal.Show(identity, loginRes.ErrorText, out var onSubmit, out var onCancel);
                modal.SubmitHandler = (code) =>
                {
                    modal.SetBusy(true, "Verificando...");
                    CoroutineHost.Run(VerifyTwoFa(challenge, code, (res) =>
                    {
                        if (res != null && res.code == 0 && res.data != null && !string.IsNullOrEmpty(res.data.token))
                        {
                            webToken = res.data.token;
                            if (!string.IsNullOrEmpty(res.data.account)) account = res.data.account;
                            verified = true;
                            modal.Close();
                        }
                        else
                        {
                            string err = res?.ErrorText;
                            modal.SetBusy(false, string.IsNullOrEmpty(err) ? "Código 2FA incorrecto." : err);
                        }
                    }));
                };
                modal.CancelHandler = () =>
                {
                    cancelled = true;
                    modal.Close();
                };

                while (!verified && !cancelled && modal != null && modal.gameObject != null)
                    yield return null;

                if (!verified)
                {
                    Finish(false, null, 0);
                    yield break;
                }
            }
            else
            {
                if (loginRes.code == 503)
                    ShowNotice(loginRes.ErrorText ?? "El servidor está en mantenimiento.");
                Finish(false, null, loginRes.code == 401 ? 401 : loginRes.code);
                yield break;
            }

            if (string.IsNullOrEmpty(webToken))
            {
                Finish(false, null, 401);
                yield break;
            }

            PlayerPrefs.SetString(PrefToken, webToken);
            PlayerPrefs.SetString(PrefAccount, account);
            PlayerPrefs.SetString(PrefServer, serverBase);
            PlayerPrefs.Save();

            // 3. Exchange webToken -> launch_code -> sdk token
            string launchCode = null;
            int lcCode = -1;
            string lcMsg = null;
            yield return FetchLaunchCode(webToken, (lc, c, m) => { launchCode = lc; lcCode = c; lcMsg = m; });

            if (string.IsNullOrEmpty(launchCode))
            {
                if (lcCode == 503 || (!string.IsNullOrEmpty(lcMsg) && lcMsg.IndexOf("mantenimiento", StringComparison.OrdinalIgnoreCase) >= 0))
                {
                    ShowNotice(lcMsg ?? "El servidor está en mantenimiento. Inténtalo de nuevo más tarde.");
                    Finish(false, null, 503);
                }
                else
                {
                    if (!string.IsNullOrEmpty(lcMsg)) ShowNotice(lcMsg);
                    Finish(false, null, lcCode);
                }
                yield break;
            }

            yield return ExchangeLaunchCode(account, launchCode, Finish);
        }

        private static IEnumerator FetchGateKey(string serverBase)
        {
            using (var req = UnityWebRequest.Get(serverBase + "/ro3emu/gate-key.pem"))
            {
                req.timeout = 5;
                yield return req.SendWebRequest();
                if (req.result == UnityWebRequest.Result.Success)
                {
                    string pem = req.downloadHandler?.text;
                    if (!string.IsNullOrEmpty(pem) && pem.Contains("BEGIN RSA PUBLIC KEY"))
                    {
                        _gateKeyPem = pem.Replace("\r\n", "\n").Trim();
                        _gateKeyServerBase = serverBase;
                        Debug.Log("[Ro3Ios.Auth] Fetched gate-key.pem from " + serverBase);
                    }
                }
            }
        }

        private static IEnumerator VerifyTwoFa(string challenge, string code, Action<ApiResponse> done)
        {
            string body = JsonUtility.ToJson(new TwoFaReq { challenge = challenge, code = (code ?? "").Trim() });
            ApiResponse res = null;
            yield return PostJson(ServerBase + "/api/auth/login/2fa", body, (_, txt) => res = Parse(txt));
            done?.Invoke(res);
        }

        private static IEnumerator FetchLaunchCode(string webToken, Action<string, int, string> done)
        {
            string body = JsonUtility.ToJson(new LaunchCodeReq { token = webToken });
            ApiResponse res = null;
            long http = 0;
            yield return PostJson(ServerBase + "/api/auth/launchcode", body, (h, txt) => { http = h; res = Parse(txt); });
            if (res != null && res.code == 0 && res.data != null && !string.IsNullOrEmpty(res.data.launch_code))
                done?.Invoke(res.data.launch_code, 0, null);
            else
                done?.Invoke(null, res != null && res.code >= 0 ? res.code : (int)http, res?.ErrorText);
        }

        private static IEnumerator ExchangeLaunchCode(string identity, string credential, Action<bool, string, long> finish)
        {
            string form = "identity=" + Uri.EscapeDataString(identity)
                        + "&credential=" + Uri.EscapeDataString(credential)
                        + "&channel_id=15";
            using (var req = new UnityWebRequest(ServerBase + "/sdk/login", "POST"))
            {
                req.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(form));
                req.downloadHandler = new DownloadHandlerBuffer();
                req.timeout = 15;
                req.SetRequestHeader("Content-Type", "application/x-www-form-urlencoded");
                yield return req.SendWebRequest();

                if (req.result != UnityWebRequest.Result.Success && string.IsNullOrEmpty(req.downloadHandler?.text))
                {
                    ShowNotice("Error de conexión con /sdk/login.");
                    finish(false, null, 0);
                    yield break;
                }

                var res = Parse(req.downloadHandler?.text);
                string sdkToken = res?.data?.token;
                if (res != null && res.code == 0 && !string.IsNullOrWhiteSpace(sdkToken))
                {
                    Debug.Log("[Ro3Ios.Auth] SDK login ok for " + identity);
                    finish(true, sdkToken, 0);
                    yield break;
                }

                long code = res != null ? res.code : (long)req.responseCode;
                if (code == 503)
                    ShowNotice(res?.ErrorText ?? "El servidor está en mantenimiento. Inténtalo de nuevo más tarde.");
                else if (code != 401 && !string.IsNullOrEmpty(res?.ErrorText))
                    ShowNotice(res.ErrorText);
                finish(false, null, code == 401 ? 401 : code);
            }
        }

        private static IEnumerator PostJson(string url, string json, Action<long, string> done)
        {
            using (var req = new UnityWebRequest(url, "POST"))
            {
                req.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(json));
                req.downloadHandler = new DownloadHandlerBuffer();
                req.timeout = 15;
                req.SetRequestHeader("Content-Type", "application/json");
                yield return req.SendWebRequest();
                done?.Invoke(req.responseCode, req.downloadHandler?.text);
            }
        }

        private static ApiResponse Parse(string json)
        {
            if (string.IsNullOrWhiteSpace(json)) return null;
            try { return JsonUtility.FromJson<ApiResponse>(json); }
            catch { return null; }
        }

        private static void ShowNotice(string text)
        {
            if (string.IsNullOrEmpty(text)) return;
            Debug.LogWarning("[Ro3Ios.Auth] " + text);
            CoroutineHost.Run(ShowBannerCoroutine(text));
        }

        private static IEnumerator ShowBannerCoroutine(string text)
        {
            var go = CreateUiCanvas("Ro3AuthNotice", out var root);
            var card = MakePanel(root, new Vector2(680, 96), new Vector2(0, 260), new Color(0.08f, 0.09f, 0.14f, 0.94f));
            var txt = MakeText(card, "Msg", text, 24, Color.white, TextAlignmentOptions.Center, new Vector2(640, 76), Vector2.zero);
            yield return new WaitForSecondsRealtime(5.5f);
            if (go != null) UnityEngine.Object.Destroy(go);
        }

        private class CoroutineHost : MonoBehaviour
        {
            private static CoroutineHost _inst;
            public static void Run(IEnumerator routine)
            {
                if (_inst == null)
                {
                    var go = new GameObject("Ro3AuthHost");
                    DontDestroyOnLoad(go);
                    _inst = go.AddComponent<CoroutineHost>();
                }
                _inst.StartCoroutine(routine);
            }
        }

        private sealed class TwoFaModal : MonoBehaviour
        {
            public Action<string> SubmitHandler;
            public Action CancelHandler;

            private TMP_InputField _input;
            private TextMeshProUGUI _status;
            private Button _submitBtn;
            private Button _cancelBtn;

            public static TwoFaModal Show(string account, string subtitle, out Action<string> _, out Action __)
            {
                _ = null;
                __ = null;
                var canvasGo = CreateUiCanvas("Ro3TwoFaModal", out var root);
                var modal = canvasGo.AddComponent<TwoFaModal>();

                var dim = MakePanel(root, new Vector2(4000, 4000), Vector2.zero, new Color(0f, 0f, 0f, 0.65f));

                var card = MakePanel(root, new Vector2(540, 340), Vector2.zero, new Color(0.11f, 0.12f, 0.17f, 0.98f));
                MakeText(card, "Title", "Autenticación 2FA (" + account + ")", 28, new Color(1f, 0.88f, 0.55f, 1f),
                    TextAlignmentOptions.Center, new Vector2(480, 42), new Vector2(0, 120));

                string sub = string.IsNullOrEmpty(subtitle) ? "Introduce tu código de 6 dígitos de Google Authenticator" : subtitle;
                MakeText(card, "Sub", sub, 20, new Color(0.85f, 0.88f, 0.94f, 1f),
                    TextAlignmentOptions.Center, new Vector2(480, 44), new Vector2(0, 72));

                modal._input = MakeInput(card, new Vector2(360, 58), new Vector2(0, 10));
                modal._status = MakeText(card, "Status", "", 19, new Color(1f, 0.45f, 0.45f, 1f),
                    TextAlignmentOptions.Center, new Vector2(480, 32), new Vector2(0, -45));

                modal._cancelBtn = MakeButton(card, "Cancelar", new Vector2(180, 54), new Vector2(-110, -110), new Color(0.28f, 0.30f, 0.36f, 1f));
                modal._submitBtn = MakeButton(card, "Verificar", new Vector2(200, 54), new Vector2(110, -110), new Color(0.82f, 0.62f, 0.22f, 1f));

                modal._cancelBtn.onClick.AddListener(() => modal.CancelHandler?.Invoke());
                modal._submitBtn.onClick.AddListener(() =>
                {
                    string code = (modal._input.text ?? "").Trim();
                    if (code.Length < 6)
                    {
                        modal.SetBusy(false, "Ingresa el código de 6 dígitos.");
                        return;
                    }
                    modal.SubmitHandler?.Invoke(code);
                });

                modal._input.ActivateInputField();
                return modal;
            }

            public void SetBusy(bool busy, string message)
            {
                if (_submitBtn != null) _submitBtn.interactable = !busy;
                if (_cancelBtn != null) _cancelBtn.interactable = !busy;
                if (_status != null)
                {
                    _status.color = busy ? new Color(0.75f, 0.85f, 1f, 1f) : new Color(1f, 0.45f, 0.45f, 1f);
                    _status.text = message ?? "";
                }
            }

            public void Close()
            {
                Destroy(gameObject);
            }
        }

        private static GameObject CreateUiCanvas(string name, out RectTransform root)
        {
            var go = new GameObject(name);
            UnityEngine.Object.DontDestroyOnLoad(go);
            var canvas = go.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 30000;
            var scaler = go.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 0.5f;
            go.AddComponent<GraphicRaycaster>();
            root = go.GetComponent<RectTransform>();
            return go;
        }

        private static RectTransform MakePanel(RectTransform parent, Vector2 size, Vector2 pos, Color color)
        {
            var go = new GameObject("Panel", typeof(RectTransform));
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = size;
            rt.anchoredPosition = pos;
            var img = go.AddComponent<Image>();
            img.color = color;
            return rt;
        }

        private static TMP_Text FindGameTmpFont()
        {
            return Resources.FindObjectsOfTypeAll<TMP_Text>().FirstOrDefault(t => t != null && t.font != null);
        }

        private static TextMeshProUGUI MakeText(RectTransform parent, string name, string text, float size, Color color, TextAlignmentOptions align, Vector2 box, Vector2 pos)
        {
            var go = new GameObject(name, typeof(RectTransform));
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = box;
            rt.anchoredPosition = pos;
            var t = go.AddComponent<TextMeshProUGUI>();
            var sample = FindGameTmpFont();
            if (sample != null)
            {
                t.font = sample.font;
                t.fontSharedMaterial = sample.fontSharedMaterial;
            }
            t.text = text;
            t.fontSize = size;
            t.color = color;
            t.alignment = align;
            t.raycastTarget = false;
            return t;
        }

        private static TMP_InputField MakeInput(RectTransform parent, Vector2 size, Vector2 pos)
        {
            var box = MakePanel(parent, size, pos, new Color(0.05f, 0.06f, 0.09f, 1f));

            var vpGo = new GameObject("Viewport", typeof(RectTransform));
            var vp = (RectTransform)vpGo.transform;
            vp.SetParent(box, false);
            vp.anchorMin = Vector2.zero;
            vp.anchorMax = Vector2.one;
            vp.offsetMin = new Vector2(14, 6);
            vp.offsetMax = new Vector2(-14, -6);
            vpGo.AddComponent<RectMask2D>();

            var ph = MakeText(vp, "Placeholder", "000000", 28, new Color(1f, 1f, 1f, 0.35f), TextAlignmentOptions.Center, size, Vector2.zero);
            ph.rectTransform.anchorMin = Vector2.zero; ph.rectTransform.anchorMax = Vector2.one; ph.rectTransform.sizeDelta = Vector2.zero;

            var txt = MakeText(vp, "Text", "", 30, Color.white, TextAlignmentOptions.Center, size, Vector2.zero);
            txt.rectTransform.anchorMin = Vector2.zero; txt.rectTransform.anchorMax = Vector2.one; txt.rectTransform.sizeDelta = Vector2.zero;

            var input = box.gameObject.AddComponent<TMP_InputField>();
            input.textViewport = vp;
            input.textComponent = txt;
            input.placeholder = ph;
            if (txt.font != null) input.fontAsset = txt.font;
            input.contentType = TMP_InputField.ContentType.IntegerNumber;
            input.characterLimit = 8;
            input.caretColor = Color.white;
            input.selectionColor = new Color(0.4f, 0.6f, 1f, 0.4f);
            return input;
        }

        private static Button MakeButton(RectTransform parent, string label, Vector2 size, Vector2 pos, Color bg)
        {
            var rt = MakePanel(parent, size, pos, bg);
            var btn = rt.gameObject.AddComponent<Button>();
            btn.targetGraphic = rt.GetComponent<Image>();
            MakeText(rt, "Label", label, 24, Color.white, TextAlignmentOptions.Center, size, Vector2.zero);
            return btn;
        }
    }
}
