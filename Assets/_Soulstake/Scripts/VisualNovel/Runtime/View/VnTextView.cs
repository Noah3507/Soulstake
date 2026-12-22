using TMPro;
using UnityEngine;

namespace Soulstake.VisualNovel
{
    /// <summary>Dialogue box, place caption and poem. Exactly one of them shows the current line.</summary>
    public sealed class VnTextView : MonoBehaviour
    {
        [SerializeField] private GameObject _box;
        [SerializeField] private GameObject _namePlate;
        [SerializeField] private TMP_Text _name;
        [SerializeField] private TMP_Text _body;
        [SerializeField] private GameObject _nextMark;
        [SerializeField] private CanvasGroup _caption;
        [SerializeField] private TMP_Text _captionText;
        [SerializeField] private CanvasGroup _poem;
        [SerializeField] private TMP_Text _poemText;

        private TMP_Text _faded;
        private float _fadedAlpha;

        public bool BoxVisible => _box.activeSelf;
        public bool CaptionVisible => _caption.gameObject.activeSelf;
        public bool PoemVisible => _poem.gameObject.activeSelf;
        public TMP_Text Body => _body;
        public TMP_Text Name => _name;
        public TMP_Text Poem => _poemText;
        public bool NextMarkVisible => _nextMark.activeSelf;

        public void Render(VnRunner runner, VnSettings settings)
        {
            var d = runner.State.Dialogue;
            var blackout = settings.Engine.HideDialogueOnBlackout && runner.State.Cover.Value >= 1;
            // Inside the box a poem looks like ordinary dialogue; only the way it appears differs.
            var look = settings.LookFor(d.Style == VnTextStyle.Poem && d.UsesBox ? VnTextStyle.Normal : d.Style);

            _box.SetActive(d.Visible && d.UsesBox && !blackout);
            _caption.gameObject.SetActive(d.Visible && d.Style == VnTextStyle.Caption);
            _poem.gameObject.SetActive(d.Visible && d.Style == VnTextStyle.Poem && !d.UsesBox);

            if (_box.activeSelf)
            {
                Apply(_body, d, look);
                if (d.Style == VnTextStyle.Poem) FadeNewestLine(_body, d);
                _namePlate.SetActive(!string.IsNullOrEmpty(d.SpeakerName));
                _name.text = d.SpeakerName ?? string.Empty;
                _nextMark.SetActive(runner.ReadyForInput && Mathf.Repeat(Time.unscaledTime, 1) < 0.65f);
            }
            else if (_caption.gameObject.activeSelf)
            {
                Apply(_captionText, d, look);
                _caption.alpha = d.Alpha.Value;
            }
            else if (_poem.gameObject.activeSelf)
            {
                Apply(_poemText, d, look);
                _poem.alpha = d.Alpha.Value;
                FadeNewestLine(_poemText, d);
            }
        }

        private static void Apply(TMP_Text target, VnDialogueState d, VnTextLook look)
        {
            // The full text is laid out from the start, so typing never moves words between lines.
            if (target.text != d.Text) target.text = d.Text;
            target.color = look.Color;
            target.fontSize = look.FontSize;
            target.alignment = look.Alignment;
            target.maxVisibleCharacters = d.Complete ? int.MaxValue : d.VisibleCharacters;
        }

        private void FadeNewestLine(TMP_Text target, VnDialogueState d)
        {
            // The last step to full opacity must be drawn too, so compare with what was drawn before.
            if (_faded == target && _fadedAlpha == d.LineAlpha.Value && !target.havePropertiesChanged) return;
            _faded = target;
            _fadedAlpha = d.LineAlpha.Value;
            target.ForceMeshUpdate();
            var info = target.textInfo;
            var alpha = (byte)Mathf.RoundToInt(d.LineAlpha.Value * 255);
            for (var i = d.NewestLineStart; i < info.characterCount; i++)
            {
                var c = info.characterInfo[i];
                if (!c.isVisible) continue;
                var colors = info.meshInfo[c.materialReferenceIndex].colors32;
                for (var v = 0; v < 4; v++) colors[c.vertexIndex + v].a = alpha;
            }
            target.UpdateVertexData(TMP_VertexDataUpdateFlags.Colors32);
        }
    }
}
