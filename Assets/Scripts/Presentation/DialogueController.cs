using System;
using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace OneBack.Presentation
{
    /// <summary>
    /// Drives the VN-style dialogue box: shows a line, gates advancement on a tap. Bound to raw
    /// scene references the same way CardView is bound, rather than being a MonoBehaviour itself.
    /// </summary>
    public sealed class DialogueController
    {
        private GameObject _box;
        private TMP_Text _nameText;
        private Image _portraitImage;
        private TMP_Text _bodyText;
        private Button _advanceButton;
        private GameObject _advanceIndicator;
        private MascotPortraits _portraits;

        private bool _advanceReady;
        private bool _advanceRequested;

        public void Bind(GameObject box, TMP_Text nameText, Image portraitImage, TMP_Text bodyText,
                          Button advanceButton, GameObject advanceIndicator, MascotPortraits portraits)
        {
            _box = box ?? throw new ArgumentNullException(nameof(box));
            _nameText = nameText ?? throw new ArgumentNullException(nameof(nameText));
            _portraitImage = portraitImage ?? throw new ArgumentNullException(nameof(portraitImage));
            _bodyText = bodyText ?? throw new ArgumentNullException(nameof(bodyText));
            _advanceButton = advanceButton ?? throw new ArgumentNullException(nameof(advanceButton));
            _advanceIndicator = advanceIndicator ?? throw new ArgumentNullException(nameof(advanceIndicator));
            _portraits = portraits ?? throw new ArgumentNullException(nameof(portraits));

            _advanceButton.onClick.AddListener(RequestAdvance);
            _advanceIndicator.SetActive(false);
            _box.SetActive(false);
        }

        public void Show(DialogueLine line)
        {
            _box.SetActive(true);
            _nameText.text = line.Speaker;
            _bodyText.text = line.Text;
            _portraitImage.sprite = _portraits.Get(line.PortraitKey);
        }

        public void Hide() => _box.SetActive(false);

        private void RequestAdvance()
        {
            if (_advanceReady) _advanceRequested = true;
        }

        public IEnumerator WaitForAdvance()
        {
            _advanceRequested = false;
            _advanceReady = true;
            _advanceIndicator.SetActive(true);

            while (!_advanceRequested) yield return null;

            _advanceReady = false;
            _advanceIndicator.SetActive(false);
        }

        public IEnumerator ShowAndWaitForAdvance(DialogueLine line)
        {
            Show(line);
            yield return WaitForAdvance();
        }

        public IEnumerator ShowAndHoldMs(DialogueLine line, int milliseconds, float timeScale)
        {
            Show(line);
            yield return new WaitForSecondsRealtime(milliseconds / 1000f * timeScale);
        }
    }
}
