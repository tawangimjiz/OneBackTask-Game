using UnityEngine;
using UnityEngine.UI;

namespace OneBack.Presentation
{
    /// <summary>
    /// Puts a single card on screen, and nothing else. No timing, no state machine, no answer
    /// handling - TrialRunner owns all of that.
    ///
    /// WHY THE BACK RATHER THAN AN EMPTY RECT (spec 8.3). Blank phases show card_back.png. It is
    /// equally information-free, but it keeps a card-shaped object on screen so the layout never
    /// jumps between phases. Together with the blank gap itself (spec 6.1) that removes both cues a
    /// patient could use to answer a match trial without recalling anything: the gap removes the
    /// "screen never changed" cue, and the back removes the "something moved" cue.
    ///
    /// CurrentCardIndex is deliberately nullable rather than a -1 sentinel. -1 is a valid-looking
    /// int that arithmetic will happily consume; null cannot be mistaken for a deck position.
    /// </summary>
    public sealed class CardView : MonoBehaviour
    {
        private Image _image;
        private CardCatalog _catalog;

        /// <summary>The deck index currently displayed, or null while the back is showing.</summary>
        public int? CurrentCardIndex { get; private set; }

        /// <summary>True while the card back is showing, i.e. during any blank phase.</summary>
        public bool IsShowingBack => CurrentCardIndex == null;

        /// <summary>
        /// Wires the view to the scene's card Image and the loaded catalogue, and leaves the back
        /// showing. Binding into a face-up state would mean the first thing a patient sees depends
        /// on whatever the scene happened to be saved with.
        /// </summary>
        public void Bind(Image image, CardCatalog catalog)
        {
            _image = image;
            _catalog = catalog;
            ShowBack();
        }

        public void ShowCard(int index)
        {
            CurrentCardIndex = index;
            if (_image != null && _catalog != null)
            {
                _image.sprite = _catalog.GetCard(index);
                _image.enabled = true;
            }
        }

        public void ShowBack()
        {
            CurrentCardIndex = null;
            if (_image != null && _catalog != null)
            {
                _image.sprite = _catalog.CardBack;
                _image.enabled = true;
            }
        }
    }
}
