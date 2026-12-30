using System;
using TMPro;
using UnityEngine;

namespace Soulstake.Investigation
{
    /// <summary>The incense has burned down. Nothing is left but to start the chapter again. Provisional.</summary>
    public sealed class DefeatView : MonoBehaviour
    {
        [SerializeField] private TMP_Text _notice;
        [SerializeField] private InvestigationButton _restart;

        public Func<bool> InputOpen { get; set; }
        public event Action RestartClicked;

        public bool Visible => gameObject.activeSelf;
        public string Notice => _notice.text;
        public InvestigationButton RestartButton => _restart;

        public void Open()
        {
            _notice.text = InvestigationText.Defeat;
            _restart.Bind(() => InputOpen != null && InputOpen(), () => RestartClicked?.Invoke());
            _restart.Show(InvestigationText.Restart);
            gameObject.SetActive(true);
        }

        public void Close() => gameObject.SetActive(false);
    }
}
