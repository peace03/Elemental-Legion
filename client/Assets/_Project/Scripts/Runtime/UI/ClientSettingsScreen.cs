using System;
using System.Collections.Generic;
using ElementalLegion.Client.Input;
using ElementalLegion.Shared.Sim;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace ElementalLegion.Client.UI
{
    /// <summary>공용 설정 화면의 키 입력 대기와 해상도 확인을 소유한다.</summary>
    internal sealed class ClientSettingsScreen : MonoBehaviour
    {
        private static readonly string[] KeyNames =
        {
            "위로 이동", "아래로 이동", "왼쪽 이동", "오른쪽 이동",
            "보조 위", "보조 아래", "보조 왼쪽", "보조 오른쪽", "4분대 → 1분대 집결", "게임 메뉴", "현황 (누르고 있기)",
            "분대 1 선택·이동", "분대 2 선택·이동", "분대 3 선택·이동", "분대 4 선택·이동",
            "야전 병력 전체 선택", "본진으로 화면 이동", "선택 병력 귀환", "기지 전체 양자 철수",
            "양성 창 열기·닫기", "건설 창 열기·닫기", "분열 (커서 방향)"
        };
        private const string ShortcutHint = "분대 키를 눌렀다 떼면 선택합니다. 출발 분대 키를 누른 채 목적 분대 키를 누르면 병력을 보냅니다.";
        private ObservatoryUi ui;
        private ClientPreferences preferences;
        private ControlBindings controls;
        private Action applyPreferences, close;
        private RectTransform canvas, page, display, bindings, confirmation;
        private RectTransform audioPage, videoPage, accessibilityPage;
        private readonly UnityEngine.UI.Button[] tabs = new UnityEngine.UI.Button[4];
        private UnityEngine.UI.Button displayApply;
        private CanvasGroup pageGroup;
        private RawImage backdropArt;
        private TMP_Text status, keyStatus, displayTimer;
        private TMP_Dropdown resolution, mode, vsync, limit, scale, motion;
        private List<Vector2Int> sizes;
        private readonly TMP_Text[] keyLabels = new TMP_Text[ControlBindings.Count];
        private int capturing = -1, capturedAt = -1;
        private bool savedNavigation;
        private EventSystem capturedEventSystem;
        private double confirmUntil;
        private ClientPreferences.DisplayOptions candidate;
        private const int ConfirmationSeconds = 15;
        private MenuSettingsDial countdown;
        internal bool UseBattlefieldPresentation { get; set; }
        private bool Menu => !UseBattlefieldPresentation;
        internal bool Capturing => capturing >= 0 || capturedAt == Time.frameCount;

        internal void Build(ObservatoryUi skin, ClientPreferences state, ControlBindings bindingsModel,
            Action apply, Action back, Action<int> previewAudio)
        {
            ui = Menu ? MenuUiArt.Skin(skin) : skin;
            preferences = state;
            controls = bindingsModel;
            applyPreferences = apply;
            close = back;
            canvas = ObservatoryUi.Canvas(transform, "Settings canvas", 60);
            backdropArt = ui.Backdrop(canvas, true);
            Vector2 pageSize = Menu ? new Vector2(1184, 600) : new Vector2(1120, 620);
            page = ObservatoryUi.Panel(canvas, "Preferences", 0, 0, pageSize.x, pageSize.y, ObservatoryUi.Background);
            ObservatoryUi.Place(page, Vector2.one * 0.5f, Vector2.zero, pageSize);
            page.localScale = Vector3.one * (Menu ? .94f : .84f);
            pageGroup = page.gameObject.AddComponent<CanvasGroup>();
            if (Menu)
            {
                page.gameObject.AddComponent<MenuCanvasFit>().Initialize(canvas, .94f);
                MenuUiArt.ApplyBackdrop(backdropArt);
                MenuUiArt.Frame(page);
                MenuUiArt.Crest(ui, page, 466, -44, 252, 82);
                ui.Label(page, "Heading", "설정", 38, 42, 22, 430, 55, MenuUiArt.Text);
                ObservatoryUi.Panel(page, "Section divider", 242, 124, 1, 413, MenuUiArt.Rule);
            }
            else ui.Label(page, "Heading", "설정", 37, 220, 20, 680, 54).alignment = TextAlignmentOptions.Center;
            var backButton = ui.Button(page, "돌아가기", Menu ? 1006 : 935, Menu ? 30 : 26, Menu ? 144 : 161, 43, Back, cue: "menu_cancel_back");
            ObservatoryUi.Panel(page, "Header divider", Menu ? 36 : 24, 91, Menu ? 1112 : 1072, 1, Menu ? (Color)MenuUiArt.Rule : ObservatoryUi.Gold);
            string[] sections = { "음향", "화면", "표현", "조작 키" };
            for (int index = 0; index < sections.Length; index++)
            {
                int selected = index;
                tabs[index] = Menu
                    ? ui.Button(page, sections[index], 34, 126 + index * 75, 188, 58, () => SwitchTab(selected))
                    : ui.Button(page, sections[index], 20, 112 + index * 64, 156, 51, () => SwitchTab(selected));
            }
            BuildDisplay(previewAudio);
            BuildBindings();
            if (Menu)
            {
                foreach (var button in page.GetComponentsInChildren<Button>(true)) MenuUiArt.Style(button);
                MenuUiArt.Style(displayApply, primary: true);
            }
            SyncDisplay();
            SwitchTab(0);
            Scale(preferences.Display.UiPercent);
            if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(backButton.gameObject);
        }

        internal void Scale(int percent) => ObservatoryUi.SetScale(canvas.GetComponent<CanvasScaler>(), percent);

        internal void ShowOverBattlefield()
        {
            backdropArt.gameObject.SetActive(false);
            canvas.Find("Backdrop").GetComponent<Image>().color = new Color(0.015f, 0.025f, 0.045f, .38f);
        }

        private void BuildDisplay(Action<int> previewAudio)
        {
            display = ObservatoryUi.Rect(page, "Audio and display", Menu ? 250 : 202, Menu ? 108 : 112, 918, 508);
            RectTransform audio = audioPage = Section(display, "Audio", 0, 0, 430);
            string[] labels = { "전체 음량", "효과음", "UI", "BGM", "환경음" };
            int[] channels = { 0, 3, 4, 1, 2 };
            for (int index = 0; index < channels.Length; index++)
            {
                int channel = channels[index];
                int y = 23 + index * 76;
                ui.Label(audio, "Channel", labels[channel], 22, 26, y, 140, 44);
                var level = ui.Label(audio, "Volume label", "", 20, 586, y, 84, 44);
                level.alignment = TextAlignmentOptions.Center;
                void ShowLevel(float value) => level.text = value.ToString("P0");
                ShowLevel(preferences.Volume[channel]);
                var slider = ui.Slider(audio, preferences.Volume[channel], 174, y + (Menu ? 10 : 6), 400);
                if (Menu) StyleVolumeSlider(slider);
                slider.onValueChanged.AddListener(value =>
                {
                    preferences.Volume[channel] = value;
                    ShowLevel(value);
                    applyPreferences();
                    preferences.Save();
                });
                int actionsY = y;
                var mute = ui.Button(audio, preferences.Muted[channel] ? "음소거 해제" : "음소거", 679, actionsY, 116, Menu ? 36 : 44, null);
                var muteLabel = mute.GetComponentInChildren<TMP_Text>();
                mute.onClick.AddListener(() =>
                {
                    preferences.Muted[channel] = !preferences.Muted[channel];
                    muteLabel.text = preferences.Muted[channel] ? "음소거 해제" : "음소거";
                    applyPreferences();
                    preferences.Save();
                });
                if (previewAudio != null)
                    ui.Button(audio, "미리 듣기", 804, actionsY, 100, Menu ? 36 : 44, () => previewAudio(channel), cue: null);
            }

            RectTransform video = videoPage = Section(display, "Display", 0, 0, 430);
            ui.Label(video, "Video title", "화면", 25, 26, 18, 840, 37, ObservatoryUi.Gold);
            sizes = ClientPreferences.Resolutions();
            var options = sizes.ConvertAll(size => $"{size.x} × {size.y}");
            resolution = Setting(video, "해상도", options.ToArray(), 85);
            mode = Setting(video, "화면 모드", new[] { "창 모드", "테두리 없는 전체 화면" }, 149);
            vsync = Setting(video, "수직 동기화", new[] { "끄기", "켜기" }, 213);
            limit = Setting(video, "프레임 제한", new[] { "60 FPS", "120 FPS", "144 FPS", "제한 없음" }, 277);
            accessibilityPage = Section(display, "Accessibility", 0, 0, 430);
            ui.Label(accessibilityPage, "Accessibility title", "표현과 가독성", 25, 26, 18, 840, 37, ObservatoryUi.Gold);
            scale = Setting(accessibilityPage, "UI 크기", new[] { "90%", "95%", "100%", "105%", "110%" }, 85);
            motion = Setting(accessibilityPage, "UI 동작 줄이기", new[] { "끄기", "켜기" }, 149);
            ui.Label(accessibilityPage, "Accessibility hint", "원소와 소속은 색뿐 아니라 아이콘·형태·이름으로도 구분합니다.",
                17, 26, 232, 864, 68, ObservatoryUi.Muted);
            ui.Label(accessibilityPage, "Space imagery credits",
                "전장 성운 이미지 · ESO/VPHAS+ team. Acknowledgement: Cambridge Astronomical Survey Unit\n" +
                "행성 표면 · Solar System Scope / INOVE　|　CC BY 4.0 · 밀도와 색상 가공",
                15, 26, 318, 862, 75, ObservatoryUi.Muted);
            vsync.onValueChanged.AddListener(value =>
            {
                limit.interactable = value == 0;
                status.text = value == 0 ? "화면 설정을 적용할 수 있습니다." : "수직 동기화가 켜져 프레임 제한을 비활성화했습니다.";
            });
            status = ui.Label(display, "Display status", "", 15, Menu ? 26 : 4, Menu ? 425 : 447, Menu ? 635 : 690, 48, ObservatoryUi.Muted);
            displayApply = ui.Button(display, "설정 적용", Menu ? 682 : 718, Menu ? 425 : 453, 200, 43, Apply, true, "menu_confirm_action");
        }

        private RectTransform Section(RectTransform parent, string name, int x, int y, int height) =>
            Menu ? ObservatoryUi.Rect(parent, name, x, y, 918, height)
                : ObservatoryUi.Panel(parent, name, x, y, 918, height, ObservatoryUi.Surface);

        private static void StyleVolumeSlider(Slider slider)
        {
            var track = (RectTransform)slider.transform.Find("Background");
            track.GetComponent<Image>().color = MenuUiArt.Rule;
            track.anchorMin = new Vector2(0, .5f);
            track.anchorMax = new Vector2(1, .5f);
            track.sizeDelta = new Vector2(-20, 5);
            track.anchoredPosition = Vector2.zero;
            var fillArea = (RectTransform)slider.fillRect.parent;
            fillArea.anchorMin = track.anchorMin;
            fillArea.anchorMax = track.anchorMax;
            fillArea.sizeDelta = new Vector2(-20, 3);
            fillArea.anchoredPosition = Vector2.zero;
            slider.fillRect.sizeDelta = Vector2.zero;
            slider.fillRect.GetComponent<Image>().color = MenuUiArt.Gold;
            slider.handleRect.GetComponent<Image>().color = Color.clear;
            var face = ObservatoryUi.Rect(slider.handleRect, "Volume knob", 0, 0, 23, 23);
            ObservatoryUi.Place(face, Vector2.one * .5f, Vector2.zero, new Vector2(23, 23));
            var knob = face.gameObject.AddComponent<MenuSettingsDial>();
            knob.Knob();
            slider.targetGraphic = knob;
            // 얇은 선 바깥에서도 전체 높이로 슬라이더를 조작할 수 있다.
            var hit = slider.gameObject.AddComponent<Image>();
            hit.color = Color.clear;
        }

        private TMP_Dropdown Setting(RectTransform parent, string label, string[] options, int y)
        {
            ui.Label(parent, label, label, 18, 26, y, 306, 42, ObservatoryUi.Muted);
            var dropdown = ui.Dropdown(parent, options, 0, 354, y, 536);
            if (Menu && dropdown.targetGraphic is LegionUiFrame frame)
            {
                frame.color = MenuUiArt.Raised;
                frame.Style(7, 1, MenuUiArt.Rule);
                dropdown.captionText.color = MenuUiArt.Text;
            }
            return dropdown;
        }

        private void BuildBindings()
        {
            bindings = Section(page, "Keyboard bindings", Menu ? 250 : 202, Menu ? 108 : 112, 508);
            ui.Label(bindings, "Primary keys", "이동 기본 키", 21, 22, 13, 410, 34, ObservatoryUi.Gold);
            ui.Label(bindings, "Secondary keys", "이동 보조 키", 21, 467, 13, 410, 34, ObservatoryUi.Gold);
            for (int index = 0; index < ControlBindings.Count; index++)
            {
                int slot = index;
                // 양성과 건설은 같은 줄에 배치하고, 분열은 그 앞의 빈 칸을 쓴다.
                int cell = index == ControlBindings.Split ? ControlBindings.Training : index < ControlBindings.Training ? index : index + 1;
                int column = cell < ControlBindings.Rally ? cell / 4 : (cell - ControlBindings.Rally) % 2;
                int row = cell < ControlBindings.Rally ? cell % 4 : 4 + (cell - ControlBindings.Rally) / 2;
                int x = 22 + column * 445;
                int y = 48 + row * 33;
                ui.Label(bindings, KeyNames[index], KeyNames[index], 17, x, y, 193, 32);
                keyLabels[index] = ui.Button(bindings, "", x + 195, y, 218, 32,
                    () => Capture(slot)).GetComponentInChildren<TMP_Text>();
            }
            keyStatus = ui.Label(bindings, "Keyboard status", ShortcutHint, 16, 22, 412, 430, 27, ObservatoryUi.Gold);
            BuildFormation();
            ui.Button(bindings, "입력 취소", 22, 451, 154, 42, EndCapture);
            ui.Button(bindings, "기본값 복원", 185, 451, 173, 42, () =>
            {
                EndCapture();
                controls.Reset();
                SaveControls("기본 조작 키를 복원했습니다.");
            });
            BuildEdgeScroll();
        }

        /// <summary>분대 진형 방식 선택. 바꾸면 바로 저장하고 전장에 적용한다.</summary>
        internal static readonly string[] FormationNames = { "앞뒤 배치 · 전열 앞, 지원 뒤", "바깥안 배치 · 전열 바깥, 지원 안쪽" };

        private void BuildFormation()
        {
            ui.Label(bindings, "Formation label", "분대 진형", 17, 467, 412, 120, 39);
            var dropdown = ui.Dropdown(bindings, FormationNames, (int)preferences.Formation, 590, 412, 306);
            dropdown.name = "Formation mode";
            if (Menu && dropdown.targetGraphic is LegionUiFrame frame)
            {
                frame.color = MenuUiArt.Raised;
                frame.Style(7, 1, MenuUiArt.Rule);
                dropdown.captionText.color = MenuUiArt.Text;
            }
            dropdown.onValueChanged.AddListener(value =>
            {
                preferences.Formation = value == (int)FormationMode.OuterInner ? FormationMode.OuterInner : FormationMode.FrontBack;
                applyPreferences();
                preferences.Save();
            });
        }

        private void BuildEdgeScroll()
        {
            ui.Label(bindings, "Edge scroll label", "가장자리 이동 속도", 17, 384, 451, 180, 42);
            var slider = ui.Slider(bindings, 0, 570, Menu ? 461 : 460, 240);
            slider.name = "Edge scroll speed";
            slider.maxValue = ClientPreferences.MaxEdgeScroll;
            slider.SetValueWithoutNotify(preferences.EdgeScroll);
            if (Menu) StyleVolumeSlider(slider);
            var level = ui.Label(bindings, "Edge scroll value", "", 17, 822, 451, 74, 42);
            level.alignment = TextAlignmentOptions.Center;
            void ShowLevel(float value) => level.text = value <= 0 ? "끔" : $"{value:0.0}×";
            ShowLevel(preferences.EdgeScroll);
            slider.onValueChanged.AddListener(value =>
            {
                // 0.1 단위로 맞춘다.
                preferences.EdgeScroll = Mathf.Round(value * 10) / 10;
                slider.SetValueWithoutNotify(preferences.EdgeScroll);
                ShowLevel(preferences.EdgeScroll);
                applyPreferences();
                preferences.Save();
            });
        }

        private void SwitchTab(int selected)
        {
            EndCapture();
            display.gameObject.SetActive(selected < 3);
            bindings.gameObject.SetActive(selected == 3);
            audioPage.gameObject.SetActive(selected == 0);
            videoPage.gameObject.SetActive(selected == 1);
            accessibilityPage.gameObject.SetActive(selected == 2);
            displayApply.gameObject.SetActive(selected == 1 || selected == 2);
            status.text = selected == 0 ? "음량과 음소거는 즉시 적용하고 저장합니다." :
                vsync.value == 1 ? "수직 동기화가 켜져 프레임 제한을 비활성화했습니다." : "변경한 설정은 적용 버튼으로 저장합니다.";
            for (int index = 0; index < tabs.Length; index++)
            {
                if (Menu) MenuUiArt.Style(tabs[index], index == selected);
                else ui.StyleButton(tabs[index], index == selected);
            }
            RefreshKeys();
        }

        private void Capture(int slot)
        {
            EndCapture();
            capturing = slot;
            capturedAt = Time.frameCount;
            capturedEventSystem = EventSystem.current;
            if (capturedEventSystem != null)
            {
                savedNavigation = capturedEventSystem.sendNavigationEvents;
                capturedEventSystem.sendNavigationEvents = false;
            }
            RefreshKeys();
            keyStatus.text = $"{KeyNames[slot]}에 사용할 키를 누르세요.";
        }

        private void EndCapture()
        {
            if (capturing < 0) return;
            capturing = -1;
            capturedAt = Time.frameCount;
            if (capturedEventSystem != null) capturedEventSystem.sendNavigationEvents = savedNavigation;
            capturedEventSystem = null;
            RefreshKeys();
            keyStatus.text = ShortcutHint;
        }

        private void RefreshKeys()
        {
            for (int index = 0; index < keyLabels.Length; index++)
                if (keyLabels[index] != null) keyLabels[index].text = index == capturing ? "키 입력 대기…" : controls.Label(index);
        }

        private void SaveControls(string message)
        {
            controls.Save();
            applyPreferences();
            RefreshKeys();
            keyStatus.text = message;
        }

        private void Update()
        {
            if (confirmation != null)
            {
                int seconds = Mathf.CeilToInt((float)(confirmUntil - Time.unscaledTimeAsDouble));
                if (seconds <= 0) Revert();
                else if (countdown != null)
                {
                    displayTimer.SetText("{0}초", seconds);
                    countdown.SetProgress(seconds / (float)ConfirmationSeconds);
                }
                else displayTimer.SetText("{0}초 후 이전 화면 설정으로 돌아갑니다.", seconds);
            }
            if (capturing < 0 || capturedAt == Time.frameCount || !Application.isFocused || Keyboard.current == null) return;
            foreach (var key in Keyboard.current.allKeys)
            {
                if (!key.wasPressedThisFrame) continue;
                if (key.keyCode == Key.Escape)
                {
                    EndCapture();
                    return;
                }
                if (!controls.TrySet(capturing, key.keyCode, out int conflict))
                {
                    if (conflict >= 0) keyStatus.text = $"{KeyNames[conflict]}에서 쓰는 키입니다.";
                    else keyStatus.text = key.keyCode == Key.Enter ? "Enter는 메뉴의 선택에 사용하는 키입니다." : "다른 키를 선택하세요.";
                    return;
                }
                EndCapture();
                SaveControls("조작 키를 저장했습니다.");
                return;
            }
        }

        private void SyncDisplay()
        {
            var value = preferences.Display;
            resolution.SetValueWithoutNotify(Mathf.Max(0, sizes.IndexOf(value.Resolution)));
            mode.SetValueWithoutNotify(value.Fullscreen ? 1 : 0);
            vsync.SetValueWithoutNotify(value.VSync ? 1 : 0);
            limit.SetValueWithoutNotify(Mathf.Max(0, Array.IndexOf(ClientPreferences.FrameLimits, value.FrameLimit)));
            limit.interactable = !value.VSync;
            scale.SetValueWithoutNotify((value.UiPercent - 90) / 5);
            motion.SetValueWithoutNotify(value.ReduceMotion ? 1 : 0);
            status.text = value.VSync ? "수직 동기화가 켜져 프레임 제한을 비활성화했습니다." : "현재 화면 설정";
        }

        private void Apply()
        {
            candidate = new ClientPreferences.DisplayOptions
            {
                Resolution = sizes[resolution.value], Fullscreen = mode.value == 1, VSync = vsync.value == 1,
                FrameLimit = ClientPreferences.FrameLimits[limit.value], UiPercent = 90 + 5 * scale.value,
                ReduceMotion = motion.value == 1
            };
            ClientPreferences.ApplyDisplay(candidate);
            if (candidate.Resolution == preferences.Display.Resolution && candidate.Fullscreen == preferences.Display.Fullscreen)
            {
                Commit();
                return;
            }
            ShowDisplayConfirmation();
        }

        private void ShowDisplayConfirmation()
        {
            confirmation = ObservatoryUi.Panel(canvas, "Display confirmation", 0, 0, 0, 0,
                new Color(0.02f, 0.035f, 0.045f, Menu ? .76f : .9f), true);
            ObservatoryUi.Fill(confirmation);
            pageGroup.interactable = false;
            RectTransform dialog = ObservatoryUi.Panel(confirmation, "Display check", 0, 0, 480, 240, ObservatoryUi.Surface);
            Button keep;
            if (Menu)
            {
                ObservatoryUi.Place(dialog, Vector2.one * .5f, Vector2.zero, new Vector2(530, 343));
                MenuUiArt.Frame(dialog, dialog: true);
                ui.Label(dialog, "Title", "화면 설정을 유지할까요?", 30, 20, 25, 490, 50, MenuUiArt.Text).alignment = TextAlignmentOptions.Center;
                var dial = ObservatoryUi.Rect(dialog, "Time remaining", 210, 88, 110, 110);
                countdown = dial.gameObject.AddComponent<MenuSettingsDial>();
                countdown.raycastTarget = false;
                displayTimer = ui.Label(dial, "Timer", "15초", 29, 0, 0, 110, 110, MenuUiArt.Text);
                displayTimer.alignment = TextAlignmentOptions.Center;
                ui.Label(dialog, "Rollback", "시간이 지나면 이전 화면 설정으로 돌아갑니다.", 16,
                    20, 205, 490, 35, MenuUiArt.Muted).alignment = TextAlignmentOptions.Center;
                keep = ui.Button(dialog, "유지하기", 46, 260, 209, 51, Commit, true, "menu_confirm_action");
                MenuUiArt.Style(keep, primary: true);
                MenuUiArt.Style(ui.Button(dialog, "되돌리기", 275, 260, 209, 51, Revert, cue: "menu_cancel_back"));
            }
            else
            {
                ObservatoryUi.Place(dialog, Vector2.one * 0.5f, Vector2.zero, new Vector2(480, 240));
                ui.Label(dialog, "Title", "이 화면 설정을 유지할까요?", 27, 26, 19, 430, 54);
                displayTimer = ui.Label(dialog, "Timer", "15초 후 이전 화면 설정으로 돌아갑니다.", 17, 26, 85, 428, 36, ObservatoryUi.Muted);
                keep = ui.Button(dialog, "유지하기", 26, 150, 201, 47, Commit, true, "menu_confirm_action");
                ui.Button(dialog, "되돌리기", 246, 150, 208, 47, Revert, cue: "menu_cancel_back");
            }
            confirmUntil = Time.unscaledTimeAsDouble + ConfirmationSeconds;
            if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(keep.gameObject);
        }

        private void CloseConfirmation()
        {
            if (confirmation == null) return;
            confirmation.gameObject.SetActive(false);
            Destroy(confirmation.gameObject);
            confirmation = null;
            countdown = null;
            pageGroup.interactable = true;
            if (Menu && EventSystem.current != null && displayApply.isActiveAndEnabled)
                EventSystem.current.SetSelectedGameObject(displayApply.gameObject);
        }

        private void Commit()
        {
            CloseConfirmation();
            preferences.Display = candidate;
            preferences.Save();
            applyPreferences();
            status.text = "화면 설정을 저장했습니다.";
        }

        private void Revert()
        {
            ClientPreferences.ApplyDisplay(preferences.Display);
            CloseConfirmation();
            SyncDisplay();
            status.text = "이전 화면 설정으로 돌아갔습니다.";
        }

        internal void Back()
        {
            if (capturing >= 0) EndCapture();
            else if (confirmation != null) Revert();
            else close();
        }

        private void OnDisable()
        {
            EndCapture();
            if (confirmation != null) ClientPreferences.ApplyDisplay(preferences.Display);
        }
    }
}
