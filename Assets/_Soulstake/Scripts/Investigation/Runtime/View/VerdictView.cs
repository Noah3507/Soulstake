using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Soulstake.Investigation
{
    /// <summary>A cut-in: one word on a band, for a solved contradiction or the turns of the final accusation. Picture, text and sound are placeholders set in the prefab.</summary>
    public sealed class VerdictView : MonoBehaviour
    {
        /// <summary>The band opens first and the word lands on it.</summary>
        private const float BandPart = 0.35f;
        private const float WordScale = 1.8f;

        [SerializeField] private BoardClickArea _area;
        [Tooltip("Grows to its full height. Its sprite is the picture of the cut-in.")]
        [SerializeField] private RectTransform _band;
        [SerializeField] private CanvasGroup _word;
        [SerializeField] private TMP_Text _text;
        [SerializeField] private AudioSource _audio;
        [SerializeField] private AudioClip _sound;
        [SerializeField, Range(0, 1)] private float _volume = 0.8f;

        private float _time, _seconds, _hold;

        /// <summary>Asked before a press and again before a click counts.</summary>
        public Func<bool> InputOpen { get; set; }
        public event Action Clicked;

        public bool Visible => gameObject.activeSelf;
        public bool Done => _time >= _seconds;
        public float Seconds => _seconds;

        public string Word => _text.text;

        /// <param name="hold">The part at the end that stands still.</param>
        public void Play(string word, float seconds, float hold)
        {
            _area.Bind(() => InputOpen != null && InputOpen(), () => Clicked?.Invoke());
            _seconds = seconds;
            _hold = hold;
            _time = 0;
            _text.text = word;
            gameObject.SetActive(true);
            if (_sound != null) _audio.PlayOneShot(_sound, _volume);
            Step(0);
        }

        public void Step(float dt)
        {
            _time = Mathf.Min(_time + dt, _seconds);
            var moving = Mathf.Max(0.01f, _seconds - _hold);
            var t = Mathf.Clamp01(_time / moving);
            _band.localScale = new Vector3(1, Mathf.SmoothStep(0, 1, t / BandPart), 1);
            var word = Mathf.InverseLerp(BandPart, 1, t);
            _word.alpha = word;
            _word.transform.localScale = Vector3.one * Mathf.Lerp(WordScale, 1, word * word);
        }

        public void Close() => gameObject.SetActive(false);
    }
}
