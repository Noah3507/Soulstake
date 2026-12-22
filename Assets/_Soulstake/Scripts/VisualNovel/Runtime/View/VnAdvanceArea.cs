using System;
using UnityEngine;
using UnityEngine.EventSystems;

namespace Soulstake.VisualNovel
{
    /// <summary>Full-screen click target behind every button, so buttons always win over advancing.</summary>
    public sealed class VnAdvanceArea : MonoBehaviour, IPointerDownHandler
    {
        public event Action Pressed;

        public void OnPointerDown(PointerEventData eventData)
        {
            if (eventData.button == PointerEventData.InputButton.Left) Pressed?.Invoke();
        }
    }
}
