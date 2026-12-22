using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Soulstake.VisualNovel
{
    public sealed class VnChoiceView : MonoBehaviour
    {
        [SerializeField] private GameObject _panel;
        [SerializeField] private Button[] _buttons;

        private VnGroup _shown;

        public event Action<int> Chosen;

        public bool IsOpen => _panel.activeSelf;
        public IReadOnlyList<Button> Buttons => _buttons;

        private void Awake()
        {
            for (var i = 0; i < _buttons.Length; i++)
            {
                var index = i;
                _buttons[i].onClick.AddListener(() => Chosen?.Invoke(index));
            }
        }

        public void Render(VnRunner runner)
        {
            var open = runner.Status == VnStatus.Running && runner.Phase == VnPhase.Choosing;
            _panel.SetActive(open);
            var group = open ? runner.Group : null;
            if (_shown == group) return;
            _shown = group;
            // Nothing is preselected: a key pressed to advance must not pick an answer.
            if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(null);
            if (!open) return;

            var choices = group.Choices;
            for (var i = 0; i < _buttons.Length; i++)
            {
                _buttons[i].gameObject.SetActive(i < choices.Count);
                if (i < choices.Count)
                    _buttons[i].GetComponentInChildren<TMP_Text>(true).text = runner.Scenario.Strings[choices[i].TextId];
            }
        }
    }
}
