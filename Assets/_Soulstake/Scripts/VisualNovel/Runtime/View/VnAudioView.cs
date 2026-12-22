using System.Collections.Generic;
using UnityEngine;

namespace Soulstake.VisualNovel
{
    /// <summary>Two looping sources crossfade the music; a third plays one-shot effects.</summary>
    public sealed class VnAudioView : MonoBehaviour
    {
        [SerializeField] private AudioSource _musicA;
        [SerializeField] private AudioSource _musicB;
        [SerializeField] private AudioSource _effects;

        private AudioSource _current;
        private AudioSource _old;
        private string _playing;
        private float _fade;
        private int _run = -1;

        public AudioSource CurrentMusic => _current;
        public int EffectsPlayed { get; private set; }
        public bool AnyPlaying => _musicA.isPlaying || _musicB.isPlaying || _effects.isPlaying;

        public void Render(VnRunner runner, VnResourceCatalog catalog, VnSettings settings, float dt)
        {
            if (_run != runner.RunId)
            {
                _run = runner.RunId;
                Silence();
            }

            if (_playing != runner.State.BgmId)
            {
                _playing = runner.State.BgmId;
                _fade = runner.State.BgmFadeSeconds;
                if (_current != null)
                {
                    // Two sources only: when a fade is still running, the quieter track gives way.
                    var keepOld = _old != null && _old.volume > _current.volume;
                    var drop = keepOld ? _current : _old;
                    if (drop != null) Stop(drop);
                    if (!keepOld) _old = _current;
                    _current = null;
                }
                if (_playing != null)
                {
                    _current = _old == _musicA ? _musicB : _musicA;
                    _current.clip = Clip(VnResourceKind.Bgm, _playing, catalog, settings.TemporaryBgm);
                    _current.loop = true;
                    _current.volume = 0;
                    if (_current.clip != null) _current.Play();
                }
            }

            var step = _fade <= 0 ? 1 : dt / _fade * settings.BgmVolume;
            if (_current != null) _current.volume = Mathf.MoveTowards(_current.volume, settings.BgmVolume, step);
            if (_old != null)
            {
                _old.volume = Mathf.MoveTowards(_old.volume, 0, step);
                if (_old.volume <= 0)
                {
                    Stop(_old);
                    _old = null;
                }
            }

            foreach (var id in runner.TakeSounds())
            {
                var clip = Clip(VnResourceKind.Sfx, id, catalog, settings.TemporarySfx);
                if (clip == null) continue;
                _effects.PlayOneShot(clip, settings.SfxVolume);
                EffectsPlayed++;
            }
        }

        /// <summary>Length of what will really be heard, including the temporary sound. 0 when nothing plays.</summary>
        public static float SfxSeconds(string id, VnResourceCatalog catalog, VnSettings settings)
        {
            var clip = Clip(VnResourceKind.Sfx, id, catalog, settings.TemporarySfx);
            return clip != null ? clip.length : 0;
        }

        public void Silence()
        {
            Stop(_musicA);
            Stop(_musicB);
            _effects.Stop();
            _current = _old = null;
            _playing = null;
        }

        private static AudioClip Clip(VnResourceKind kind, string id, VnResourceCatalog catalog, AudioClip fallback)
        {
            var clip = catalog != null ? catalog.Find(kind, id)?.Clip : null;
            return clip != null ? clip : fallback;
        }

        private static void Stop(AudioSource source)
        {
            source.Stop();
            source.clip = null;
        }
    }
}
