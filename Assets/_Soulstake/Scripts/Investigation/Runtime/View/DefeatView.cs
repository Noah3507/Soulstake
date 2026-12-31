using System;
using TMPro;
using UnityEngine;

namespace Soulstake.Investigation
{
    /// <summary>
    /// The game is over: the incense has burned down, or the chapter has been solved. Nothing is left but to see the
    /// rest of a story that broke off, or to start the chapter again. Provisional.
    /// </summary>
    public sealed class DefeatView : MonoBehaviour
    {
        [SerializeField] private TMP_Text _notice;
        [SerializeField] private InvestigationButton _restart;
        [Tooltip("Only after a victory.")]
        [SerializeField] private InvestigationButton _resume;

        public Func<bool> InputOpen { get; set; }
        public event Action RestartClicked;
        public event Action ResumeClicked;

        public bool Visible => gameObject.activeSelf;
        public string Notice => _notice.text;
        public InvestigationButton RestartButton => _restart;
        public InvestigationButton ResumeButton => _resume;

        /// <param name="unfinished">Scenes are left that have not been seen to their end.</param>
        public void Open(string notice, bool unfinished = false)
        {
            _notice.text = notice;
            if (_resume != null)
            {
                _resume.gameObject.SetActive(unfinished);
                _resume.Bind(() => InputOpen != null && InputOpen(), () => ResumeClicked?.Invoke());
                _resume.Show(InvestigationText.Resume);
            }
            _restart.Bind(() => InputOpen != null && InputOpen(), () => RestartClicked?.Invoke());
            _restart.Show(InvestigationText.Restart);
            gameObject.SetActive(true);
        }

        public void Close() => gameObject.SetActive(false);
    }
}
