using System;
using UnityEngine;
using UnityEngine.EventSystems;

namespace Soulstake.Investigation
{
    /// <summary>
    /// Reacts to a press and release on the same object. A press made while input was closed never counts, even
    /// when input opens before the release.
    /// </summary>
    public sealed class BoardClickArea : MonoBehaviour, IPointerDownHandler, IPointerClickHandler
    {
        private Func<bool> _open;
        private Action _clicked;
        private bool _armed;

        public void Bind(Func<bool> open, Action clicked)
        {
            _open = open;
            _clicked = clicked;
        }

        private void OnDisable() => _armed = false;

        public void OnPointerDown(PointerEventData eventData) =>
            _armed = eventData.button == PointerEventData.InputButton.Left && _open != null && _open();

        public void OnPointerClick(PointerEventData eventData)
        {
            if (eventData.button != PointerEventData.InputButton.Left || !_armed) return;
            _armed = false;
            if (_open()) _clicked();
        }
    }
}
