using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Ro3Ios.Hooks
{
    /// <summary>
    /// Floating server selector pill shown while on the Unity Login screen
    /// (UI_Sys_LoginPanel), letting the player switch or configure custom RO3Emu
    /// servers even after leaving the native iOS launcher. Automatically hides
    /// once the player moves past login into character select or the game world.
    /// </summary>
    public sealed class ServerPickerOverlay : MonoBehaviour
    {
        private const int RowsPerPage = 4;

        private static ServerPickerOverlay _instance;

        private GameObject _pillCanvasGo;
        private TextMeshProUGUI _pillLabel;
        private GameObject _modalGo;
        private float _nextCheckTime;
        private bool _loginVisible;
        private int _page;

        public static void Install()
        {
            if (_instance != null) return;
            var go = new GameObject("Ro3ServerPickerOverlay");
            DontDestroyOnLoad(go);
            _instance = go.AddComponent<ServerPickerOverlay>();
        }

        private void Awake()
        {
            Servers.Changed += OnServerChanged;
            BuildPill();
        }

        private void OnDestroy()
        {
            Servers.Changed -= OnServerChanged;
            if (_pillCanvasGo != null) Destroy(_pillCanvasGo);
            if (_modalGo != null) Destroy(_modalGo);
            if (_instance == this) _instance = null;
        }

        private void Update()
        {
            if (Time.unscaledTime < _nextCheckTime) return;
            _nextCheckTime = Time.unscaledTime + 0.25f;

            bool shouldShow = IsLoginScreenVisible();
            if (shouldShow != _loginVisible)
            {
                _loginVisible = shouldShow;
                if (_pillCanvasGo != null) _pillCanvasGo.SetActive(_loginVisible);
                if (!_loginVisible) CloseModal();
            }

            if (_loginVisible && _pillLabel != null && _pillLabel.font == null)
            {
                OverlayUi.ApplyTmpFont(_pillLabel);
            }
        }

        private static bool IsLoginScreenVisible()
        {
            var panel = GameObject.Find("UI_Sys_LoginPanel(Clone)");
            if (panel != null && panel.activeInHierarchy) return true;
            var widget = GameObject.Find("UI_Sys_LoginWidget(Clone)");
            return widget != null && widget.activeInHierarchy;
        }

        private void BuildPill()
        {
            _pillCanvasGo = OverlayUi.CreateUiCanvas("Ro3ServerPillCanvas", 29000, out var root);
            var pillRt = OverlayUi.MakePanel(root, "ServerPill", new Vector2(440f, 52f), new Vector2(-36f, -24f), new Color(0.08f, 0.10f, 0.16f, 0.90f));
            pillRt.anchorMin = pillRt.anchorMax = new Vector2(1f, 1f);
            pillRt.pivot = new Vector2(1f, 1f);
            pillRt.anchoredPosition = new Vector2(-36f, -24f);

            var btn = pillRt.gameObject.AddComponent<Button>();
            btn.targetGraphic = pillRt.GetComponent<Image>();
            btn.onClick.AddListener(OpenModal);

            _pillLabel = OverlayUi.MakeText(
                pillRt,
                "Label",
                FormatPillText(),
                21f,
                new Color(1f, 0.88f, 0.55f, 1f),
                TextAlignmentOptions.Center,
                new Vector2(420f, 44f),
                Vector2.zero);

            _pillCanvasGo.SetActive(false);
        }

        private void OnServerChanged()
        {
            if (_pillLabel != null)
            {
                OverlayUi.ApplyTmpFont(_pillLabel);
                _pillLabel.text = FormatPillText();
            }
        }

        private static string FormatPillText()
        {
            var s = Servers.Selected;
            string name = s != null && !string.IsNullOrEmpty(s.name) ? s.name : "Lro3";
            if (name.Length > 26) name = name.Substring(0, 25) + "…";
            return "Servidor: " + name + "  ▾";
        }

        private void OpenModal()
        {
            _page = 0;
            ShowListModal();
        }

        private void CloseModal()
        {
            if (_modalGo != null)
            {
                Destroy(_modalGo);
                _modalGo = null;
            }
        }

        private void ShowListModal()
        {
            CloseModal();
            _modalGo = OverlayUi.CreateUiCanvas("Ro3ServerPickerModal", 29500, out var root);
            OverlayUi.MakePanel(root, "Dim", new Vector2(4000f, 4000f), Vector2.zero, new Color(0f, 0f, 0f, 0.68f));

            var card = OverlayUi.MakePanel(root, "Card", new Vector2(920f, 640f), Vector2.zero, new Color(0.10f, 0.12f, 0.18f, 0.98f));
            OverlayUi.MakeText(
                card,
                "Title",
                "Seleccionar Servidor RO3",
                30f,
                new Color(1f, 0.88f, 0.55f, 1f),
                TextAlignmentOptions.Left,
                new Vector2(600f, 44f),
                new Vector2(-120f, 270f));

            var closeBtn = OverlayUi.MakeButton(card, "Cerrar", new Vector2(140f, 44f), new Vector2(355f, 270f), new Color(0.28f, 0.30f, 0.38f, 1f), 20f);
            closeBtn.onClick.AddListener(CloseModal);

            var all = Servers.All();
            var selected = Servers.Selected;
            int totalPages = Math.Max(1, (all.Count + RowsPerPage - 1) / RowsPerPage);
            if (_page >= totalPages) _page = totalPages - 1;
            int start = _page * RowsPerPage;
            int end = Math.Min(all.Count, start + RowsPerPage);

            for (int i = start; i < end; i++)
            {
                var entry = all[i];
                int slot = i - start;
                float y = 165f - slot * 102f;
                bool isSelected = selected != null && entry.id == selected.id;

                var rowBg = isSelected
                    ? new Color(0.16f, 0.22f, 0.34f, 1f)
                    : new Color(0.14f, 0.16f, 0.22f, 0.95f);
                var row = OverlayUi.MakePanel(card, "Row_" + entry.id, new Vector2(850f, 88f), new Vector2(0f, y), rowBg);

                string title = (isSelected ? "✓ " : "") + entry.name;
                string sub = ServerEndpoints.ResolveWebBase(entry.webBase, entry.httpPort)
                           + $"  ·  HTTP {entry.httpPort} · Micro {entry.microGatePort} · Game {entry.gameGatePort}";

                OverlayUi.MakeText(
                    row,
                    "Name",
                    title,
                    22f,
                    isSelected ? new Color(1f, 0.88f, 0.55f, 1f) : Color.white,
                    TextAlignmentOptions.Left,
                    new Vector2(520f, 32f),
                    new Vector2(-140f, 16f));

                OverlayUi.MakeText(
                    row,
                    "Sub",
                    sub,
                    16f,
                    new Color(0.75f, 0.80f, 0.90f, 1f),
                    TextAlignmentOptions.Left,
                    new Vector2(540f, 26f),
                    new Vector2(-130f, -18f));

                var captured = entry;
                float btnX = 345f;
                var selectBtn = OverlayUi.MakeButton(
                    row,
                    isSelected ? "Activo" : "Elegir",
                    new Vector2(118f, 46f),
                    new Vector2(btnX, 0f),
                    isSelected ? new Color(0.16f, 0.55f, 0.36f, 1f) : new Color(0.20f, 0.45f, 0.85f, 1f),
                    19f);
                selectBtn.onClick.AddListener(() =>
                {
                    Servers.Select(captured.id);
                    CloseModal();
                });

                if (entry.editable || entry.custom)
                {
                    var editBtn = OverlayUi.MakeButton(
                        row,
                        "Editar",
                        new Vector2(104f, 46f),
                        new Vector2(btnX - 120f, 0f),
                        new Color(0.32f, 0.36f, 0.46f, 1f),
                        18f);
                    editBtn.onClick.AddListener(() => ShowEditorModal(Servers.Copy(captured), false));
                }

                if (entry.custom)
                {
                    var delBtn = OverlayUi.MakeButton(
                        row,
                        "✕",
                        new Vector2(48f, 46f),
                        new Vector2(btnX - 204f, 0f),
                        new Color(0.68f, 0.22f, 0.24f, 1f),
                        20f);
                    delBtn.onClick.AddListener(() =>
                    {
                        Servers.RemoveCustom(captured.id);
                        ShowListModal();
                    });
                }
            }

            if (totalPages > 1)
            {
                if (_page > 0)
                {
                    var prev = OverlayUi.MakeButton(card, "◀ Anterior", new Vector2(160f, 44f), new Vector2(-340f, -260f), new Color(0.26f, 0.28f, 0.34f, 1f), 18f);
                    prev.onClick.AddListener(() => { _page--; ShowListModal(); });
                }
                if (_page + 1 < totalPages)
                {
                    var next = OverlayUi.MakeButton(card, "Siguiente ▶", new Vector2(160f, 44f), new Vector2(340f, -260f), new Color(0.26f, 0.28f, 0.34f, 1f), 18f);
                    next.onClick.AddListener(() => { _page++; ShowListModal(); });
                }
            }

            var addBtn = OverlayUi.MakeButton(
                card,
                "+ Añadir servidor personalizado",
                new Vector2(380f, 52f),
                new Vector2(0f, -260f),
                new Color(0.76f, 0.56f, 0.18f, 1f),
                21f);
            addBtn.onClick.AddListener(() =>
            {
                var fresh = new ServerEntry
                {
                    id = "custom-" + DateTime.UtcNow.Ticks,
                    name = "Mi Servidor RO3",
                    webBase = "https://",
                    httpPort = ServerEndpoints.DefaultHttpPort,
                    microGatePort = ServerEndpoints.DefaultMicroGatePort,
                    gameGatePort = ServerEndpoints.DefaultGameGatePort,
                    version = "RO3Emu",
                    editable = true,
                    custom = true
                };
                ShowEditorModal(fresh, true);
            });
        }

        private void ShowEditorModal(ServerEntry entry, bool isNew)
        {
            CloseModal();
            _modalGo = OverlayUi.CreateUiCanvas("Ro3ServerEditorModal", 29500, out var root);
            OverlayUi.MakePanel(root, "Dim", new Vector2(4000f, 4000f), Vector2.zero, new Color(0f, 0f, 0f, 0.68f));

            var card = OverlayUi.MakePanel(root, "Card", new Vector2(820f, 560f), Vector2.zero, new Color(0.10f, 0.12f, 0.18f, 0.98f));
            OverlayUi.MakeText(
                card,
                "Title",
                isNew ? "Añadir servidor personalizado" : "Editar servidor",
                28f,
                new Color(1f, 0.88f, 0.55f, 1f),
                TextAlignmentOptions.Center,
                new Vector2(720f, 40f),
                new Vector2(0f, 230f));

            var nameIn = MakeLabeledRow(card, "Nombre", entry.name ?? "", "Mi Servidor", 150f, TMP_InputField.ContentType.Standard, 64);
            var urlIn = MakeLabeledRow(card, "URL / Host", entry.webBase ?? "", "https://mi-ro3.example", 80f, TMP_InputField.ContentType.Standard, 160);
            var httpIn = MakeLabeledRow(card, "HTTP Port", entry.httpPort.ToString(), "5380", 10f, TMP_InputField.ContentType.IntegerNumber, 6);
            var microIn = MakeLabeledRow(card, "MicroGate", entry.microGatePort.ToString(), "20000", -60f, TMP_InputField.ContentType.IntegerNumber, 6);
            var gameIn = MakeLabeledRow(card, "GameGate", entry.gameGatePort.ToString(), "33100", -130f, TMP_InputField.ContentType.IntegerNumber, 6);

            var status = OverlayUi.MakeText(
                card,
                "Status",
                "",
                18f,
                new Color(1f, 0.45f, 0.45f, 1f),
                TextAlignmentOptions.Center,
                new Vector2(740f, 30f),
                new Vector2(0f, -182f));

            var cancelBtn = OverlayUi.MakeButton(card, "Volver", new Vector2(200f, 52f), new Vector2(-130f, -230f), new Color(0.28f, 0.30f, 0.36f, 1f), 22f);
            cancelBtn.onClick.AddListener(ShowListModal);

            var saveBtn = OverlayUi.MakeButton(card, "Guardar y usar", new Vector2(240f, 52f), new Vector2(130f, -230f), new Color(0.16f, 0.58f, 0.36f, 1f), 22f);
            saveBtn.onClick.AddListener(() =>
            {
                string name = (nameIn.text ?? "").Trim();
                string url = (urlIn.text ?? "").Trim().TrimEnd('/');
                if (string.IsNullOrEmpty(name) || string.IsNullOrEmpty(url) || url == "https:" || url == "http:")
                {
                    status.text = "Ingresa un nombre y una URL válida.";
                    return;
                }
                if (!url.StartsWith("http://", StringComparison.OrdinalIgnoreCase) &&
                    !url.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
                {
                    url = "https://" + url;
                }
                if (!Uri.TryCreate(url, UriKind.Absolute, out _))
                {
                    status.text = "Formato de URL inválido.";
                    return;
                }
                if (!int.TryParse(httpIn.text, out int httpPort) || !ServerEntry.IsValidPort(httpPort) ||
                    !int.TryParse(microIn.text, out int microPort) || !ServerEntry.IsValidPort(microPort) ||
                    !int.TryParse(gameIn.text, out int gamePort) || !ServerEntry.IsValidPort(gamePort))
                {
                    status.text = "Todos los puertos deben estar entre 1 y 65535.";
                    return;
                }

                entry.name = name;
                entry.webBase = url;
                entry.httpPort = httpPort;
                entry.microGatePort = microPort;
                entry.gameGatePort = gamePort;
                entry.editable = true;

                if (isNew || entry.custom)
                    Servers.SelectOrAddCustom(entry);
                else
                {
                    Servers.UpdateEntry(entry);
                    Servers.Select(entry.id);
                }
                CloseModal();
            });
        }

        private static TMP_InputField MakeLabeledRow(
            RectTransform card,
            string label,
            string initialValue,
            string placeholder,
            float y,
            TMP_InputField.ContentType contentType,
            int limit)
        {
            OverlayUi.MakeText(
                card,
                "Lbl_" + label,
                label,
                20f,
                new Color(0.84f, 0.88f, 0.96f, 1f),
                TextAlignmentOptions.Left,
                new Vector2(180f, 44f),
                new Vector2(-280f, y));

            var input = OverlayUi.MakeInput(
                card,
                placeholder,
                21f,
                new Vector2(540f, 48f),
                new Vector2(95f, y),
                contentType,
                limit,
                TextAlignmentOptions.Left);
            input.text = initialValue;
            return input;
        }
    }
}
