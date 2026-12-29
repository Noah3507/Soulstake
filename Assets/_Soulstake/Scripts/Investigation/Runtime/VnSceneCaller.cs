using System;
using System.Collections.Generic;
using Soulstake.VisualNovel;

namespace Soulstake.Investigation
{
    /// <summary>
    /// The only way the investigation starts scenes. One request at a time, and each request gets exactly one
    /// answer, or none after <see cref="Cancel"/>, so an old playback can never change a newer game.
    /// </summary>
    public sealed class VnSceneCaller
    {
        private readonly VnPlayer _player;
        private Action<VnResult> _answer;

        public VnSceneCaller(VnPlayer player) => _player = player;

        public bool Busy => _answer != null;

        /// <summary>Call once when enabled, and <see cref="Detach"/> when disabled.</summary>
        public void Attach() => _player.Finished += OnFinished;

        public void Detach()
        {
            Cancel();
            _player.Finished -= OnFinished;
        }

        /// <summary>Plays the listed scenes. Without a backdrop the screen below stays visible.</summary>
        public bool TryPlay(VnScenario scenario, VnResourceCatalog catalog, IReadOnlyList<string> scenes, bool backdrop,
            Action<VnResult> answer, out string error)
        {
            error = Busy ? "이미 장면을 재생하고 있습니다." : null;
            if (error != null || !_player.TryPlay(scenario, catalog, scenes, out error)) return false;
            Show(backdrop, answer);
            return true;
        }

        /// <summary>Plays a linear scenario from its first scene.</summary>
        public void Play(VnScenario scenario, VnResourceCatalog catalog, Action<VnResult> answer)
        {
            if (Busy) throw new InvalidOperationException("이미 장면을 재생하고 있습니다.");
            _player.Play(scenario, catalog);
            Show(true, answer);
        }

        /// <summary>Stops without an answer.</summary>
        public void Cancel()
        {
            _answer = null;
            Hide();
        }

        private void Show(bool backdrop, Action<VnResult> answer)
        {
            _answer = answer;
            _player.Backdrop = backdrop;
            _player.Shown = true;
        }

        private void Hide()
        {
            _player.Shown = false;
            _player.Clear();
        }

        private void OnFinished(VnResult result)
        {
            var answer = _answer;
            if (answer == null) return;
            _answer = null;
            Hide();
            answer(result);
        }
    }
}
