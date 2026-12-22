using System.Collections.Generic;
using System.Linq;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Soulstake.VisualNovel
{
    /// <summary>Review tool: content and staging mode switches, shortcuts, position and data check results.</summary>
    public sealed class VnReviewPanel : MonoBehaviour
    {
        [SerializeField] private VnPlayer _player;
        [SerializeField] private VnContent _sample;
        [SerializeField] private GameObject _panel;
        [SerializeField] private Button _openButton;
        [SerializeField] private RectTransform _list;
        [SerializeField] private Button _buttonTemplate;
        [SerializeField] private TMP_Text _infoTemplate;
        [SerializeField] private GameObject _endMark;
        [SerializeField] private TMP_Text _endText;
        [Tooltip("Stays on screen whether or not the panel is open.")]
        [SerializeField] private GameObject _notice;
        [SerializeField] private TMP_Text _noticeText;
        [SerializeField] private InputAction _toggleAction;

        private readonly List<GameObject> _items = new List<GameObject>();
        private VnContent _content;
        private VnScenario _scenario;
        private VnReport _report = new VnReport();
        private VnStagingMode _mode = VnStagingMode.Approved;
        private TMP_Text _status;
        private string _message = "";

        public VnContent Content => _content;
        public VnScenario Scenario => _scenario;
        public VnReport Report => _report;
        public VnStagingMode Mode => _mode;
        public bool EndMarkVisible => _endMark.activeSelf;
        /// <summary>Null when hidden.</summary>
        public string Notice => _notice.activeSelf ? _noticeText.text : null;

        private void OnEnable()
        {
            _toggleAction.performed += Toggle;
            _toggleAction.Enable();
        }

        private void OnDisable()
        {
            _toggleAction.performed -= Toggle;
            _toggleAction.Disable();
        }

        private void Start()
        {
            _openButton.onClick.AddListener(() =>
            {
                _player.BlockAdvanceThisFrame();
                SetOpen(true);
            });
            _openButton.GetComponentInChildren<TMP_Text>(true).text = "검수 패널 (F1)";
            SetOpen(false);
            var local = VnContent.LocalContentProvider?.Invoke();
            Open(local != null ? local : _sample, VnStagingMode.Approved);
        }

        private void Toggle(InputAction.CallbackContext context) => SetOpen(!_panel.activeSelf);

        /// <summary>Closed by default, so the panel does not cover the stage.</summary>
        public void SetOpen(bool open)
        {
            _panel.SetActive(open);
            _openButton.gameObject.SetActive(!open);
        }

        /// <summary>Loads, validates and plays from the start. Invalid data stops here with its report.</summary>
        public void Open(VnContent content, VnStagingMode mode)
        {
            _content = content;
            _mode = mode;
            _report = new VnReport();
            _message = "";
            _player.Clear();
            _scenario = content.Load(mode, _report);
            foreach (var issue in _report.Issues)
            {
                if (issue.Severity == VnSeverity.Error) Debug.LogError(issue.ToString(), this);
                else if (issue.Severity == VnSeverity.Warning) Debug.LogWarning(issue.ToString(), this);
            }
            if (_scenario != null) _player.Play(_scenario, content.Catalog);
            var notice = NoticeText();
            _notice.SetActive(notice != null);
            if (notice != null) _noticeText.text = notice;
            Rebuild();
        }

        /// <summary>What a reviewer must know even with the panel closed.</summary>
        private string NoticeText()
        {
            if (_scenario == null) return "데이터 오류로 재생하지 않습니다. F1에서 원인을 확인하세요.";
            var counts = new List<string>();
            if (_scenario.HeldCount > 0) counts.Add($"보류된 연출 {_scenario.HeldCount}건");
            if (_scenario.SimilarCount > 0) counts.Add($"중복 의심 연출 {_scenario.SimilarCount}건");
            var held = counts.Count > 0 ? string.Join(", ", counts) + ", F1에서 확인" : null;
            if (_mode != VnStagingMode.Experimental) return held;
            var text = _scenario.ProposedCount > 0
                ? $"실험 모드: 미승인 연출 {_scenario.ProposedCount}건 포함, 검수 기준 아님"
                : "실험 모드: 등록된 미승인 연출 없음";
            return held == null ? text : text + "\n" + held;
        }

        public void Restart()
        {
            _message = "";
            if (_scenario != null) _player.Play(_scenario, _content.Catalog);
        }

        public void GoTo(VnGroup group, IReadOnlyList<string> path)
        {
            _message = _player.PlayFrom(_scenario, _content.Catalog, group, path, out var error) ? "" : error;
        }

        private void Rebuild()
        {
            foreach (var item in _items) Destroy(item);
            _items.Clear();

            AddButton("검수 패널 닫기 (F1)", () => SetOpen(false));
            _status = AddInfo();
            AddButton("처음부터 재생", Restart);
            var local = VnContent.LocalContentProvider?.Invoke();
            if (_content != _sample) AddButton("공개 샘플 열기", () => Open(_sample, VnStagingMode.Approved));
            else if (local != null) AddButton("로컬 시나리오 열기", () => Open(local, VnStagingMode.Approved));

            AddModeButton("원본만", VnStagingMode.SourceOnly);
            AddModeButton("원본 + 승인 연출", VnStagingMode.Approved);
            AddModeButton("[실험] 미승인 제안 포함", VnStagingMode.Experimental);
            AddButton("동작 줄이기 켜기/끄기", () => _player.ReduceMotion = !_player.ReduceMotion);

            if (_scenario != null)
            {
                foreach (var shortcut in _scenario.Shortcuts)
                    AddButton("바로가기: " + shortcut.Label, () => GoTo(shortcut.Group, shortcut.Path));
                foreach (var scene in _scenario.Scenes)
                    AddButton("장면: " + scene.Id, () => GoTo(scene.Groups[0], null));
            }

            var summary = AddInfo();
            var text = new StringBuilder();
            text.Append($"데이터 검증: 오류 {_report.Count(VnSeverity.Error)}, 경고 {_report.Count(VnSeverity.Warning)}, 참고 {_report.Count(VnSeverity.Info)}\n");
            foreach (var issue in _report.Issues.OrderByDescending(i => i.Severity).Take(20)) text.Append("\n• ").Append(issue).Append('\n');
            if (_report.Issues.Count > 20) text.Append("\n이하 생략. 전체는 Console 또는 검증 보고서에서 확인하세요.");
            summary.text = text.ToString();
        }

        private void AddModeButton(string label, VnStagingMode mode) =>
            AddButton((_mode == mode ? "● " : "○ ") + label, () => Open(_content, mode));

        private void AddButton(string label, UnityEngine.Events.UnityAction action)
        {
            var button = Instantiate(_buttonTemplate, _list);
            button.gameObject.SetActive(true);
            button.GetComponentInChildren<TMP_Text>(true).text = label;
            button.onClick.AddListener(() =>
            {
                _player.BlockAdvanceThisFrame();
                // Otherwise the next Space or Enter would press this button again.
                if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(null);
                action();
            });
            _items.Add(button.gameObject);
        }

        private TMP_Text AddInfo()
        {
            var info = Instantiate(_infoTemplate, _list);
            info.gameObject.SetActive(true);
            _items.Add(info.gameObject);
            return info;
        }

        private void LateUpdate()
        {
            var runner = _player.Runner;
            var ended = runner.Status == VnStatus.Completed;
            _endMark.SetActive(ended);
            if (ended && _content != null && _endText.text != _content.EndLabel) _endText.text = _content.EndLabel;

            if (!_panel.activeSelf || _status == null || _content == null) return;
            var modeName = _mode == VnStagingMode.SourceOnly ? "원본만" : _mode == VnStagingMode.Approved ? "원본 + 승인 연출" : "[실험] 미승인 제안 포함";
            var text = $"{_content.Label}\n모드: {modeName}\n" +
                       $"장면 {runner.Group?.Scene.Id ?? "-"} / 순번 {(runner.Group == null ? "-" : runner.Group.Step.ToString())}\n" +
                       $"상태: {runner.Status} / {runner.Phase}{(runner.EffectsRunning ? " + 연출 중" : "")}\n" +
                       $"표현: {runner.State.Dialogue.Style}, 동작 줄이기: {(_player.ReduceMotion ? "켜짐" : "꺼짐")}";
            if (_scenario == null) text += "\n데이터 오류로 재생하지 않습니다.";
            if (!string.IsNullOrEmpty(runner.Error)) text += "\n" + runner.Error;
            if (!string.IsNullOrEmpty(_message)) text += "\n" + _message;
            if (_status.text != text) _status.text = text;
        }
    }
}
