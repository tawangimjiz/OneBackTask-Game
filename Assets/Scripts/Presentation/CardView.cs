using System;
using System.Collections;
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
    ///
    /// THE PROPERTIES REPORT WHAT IS ON SCREEN, NOT WHAT WAS INTENDED. An earlier version assigned
    /// CurrentCardIndex first and updated the Image afterwards, behind an "if the Image and the
    /// catalogue are both there" guard - so with a null Image, ShowCard(3) reported "showing card
    /// 3, not the back" while the patient was looking at the card back, or at nothing. That is not
    /// a cosmetic difference: almost every test in TrialRunnerTests observes these two properties
    /// rather than the Image, so a null ScreenRefs.CardImage would leave every phase test green
    /// while the patient saw no cards at all. That is the exact shape of the Task 11 blocker, where
    /// 216 passing tests coexisted with a scene that could not process a tap. So: the Image is
    /// written first and the state after, Bind refuses a null Image or catalogue, and both
    /// properties report "nothing" whenever this view is not bound to a live Image.
    /// </summary>
    public sealed class CardView : MonoBehaviour
    {
        /// <summary>
        /// Visual flip durations, equalized in both directions per product request. Cosmetic only -
        /// the sprite and the CurrentCardIndex/IsShowingBack properties still change synchronously
        /// inside ShowCard/ShowBack (see the class comment), so this animation cannot desynchronise
        /// what the tests observe from what is on screen. It also does not gate TrialRunner's phase
        /// timers, which keep running on TierConfig's clinical timings regardless of whether the
        /// flip has finished playing.
        /// </summary>
        private const float BackToFrontSeconds = 0.5f;
        private const float FrontToBackSeconds = 0.5f;

        /// <summary>
        /// Held after a card's FRONT finishes flipping into view, so the patient has time to
        /// read/view it before CardView considers the flip-and-hold cycle done. Not applied when
        /// flipping to the back (ShowBack) - there is nothing on the back to read. This is cosmetic
        /// only: TrialRunner's own ProbeMs/ReferenceMs timers are what actually gate how long a card
        /// stays on screen for scoring purposes (spec 6/9.3); this just delays when a new flip is
        /// free to start.
        /// </summary>
        private const float FrontReadHoldSeconds = 6f;

        private Image _image;
        private CardCatalog _catalog;
        private int? _shownIndex;
        private Coroutine _flipRoutine;

        /// <summary>True once this view has a live Image and catalogue to draw with.</summary>
        private bool Bound => _image != null && _catalog != null;

        /// <summary>
        /// The deck index currently displayed; null while the back is showing, and also null when
        /// nothing is displayed at all because the view is not bound.
        /// </summary>
        public int? CurrentCardIndex => Bound ? _shownIndex : null;

        /// <summary>
        /// True while the card back is showing, i.e. during any blank phase.
        ///
        /// Deliberately NOT "CurrentCardIndex == null": an unbound view shows no card AND no back,
        /// and reporting the back would be a claim about a screen this view is not drawing to.
        /// </summary>
        public bool IsShowingBack => Bound && !_shownIndex.HasValue;

        /// <summary>
        /// Wires the view to the scene's card Image and the loaded catalogue, and leaves the back
        /// showing. Binding into a face-up state would mean the first thing a patient sees depends
        /// on whatever the scene happened to be saved with.
        ///
        /// Both arguments are required. Accepting a null Image quietly is how a session runs its
        /// full length, phase timings and all, with nothing on screen for the patient to remember.
        /// </summary>
        public void Bind(Image image, CardCatalog catalog)
        {
            if (image == null)
                throw new ArgumentNullException(
                    nameof(image),
                    "CardView.Bind(): the card Image is null. Every phase would still run to time " +
                    "and every test that watches CurrentCardIndex would still pass, while the " +
                    "patient saw no card at all.");

            if (catalog == null)
                throw new ArgumentNullException(
                    nameof(catalog),
                    "CardView.Bind(): the card catalogue is null, so there are no sprites to show.");

            _image = image;
            _catalog = catalog;
            ShowBack();
        }

        public void ShowCard(int index)
        {
            RequireBound(nameof(ShowCard));

            // GetCard throws for an index outside the deck. Resolving the sprite BEFORE touching
            // any state means a bad index cannot leave CurrentCardIndex pointing at a card that was
            // never displayed.
            Sprite sprite = _catalog.GetCard(index);

            _image.sprite = sprite;
            _image.color = Opaque;
            _image.enabled = true;
            _shownIndex = index;

            // Transition animation for the back-of-Card-1 -> front-of-Card-2 case (spec 6.1's
            // reference-then-probe sequence, and every trial-to-trial handoff): unconditional, so
            // every card that comes on screen flips in the same way regardless of what was showing
            // a moment ago - the back, or a different card entirely.
            PlayFlip(BackToFrontSeconds, FrontReadHoldSeconds);
        }

        public void ShowBack()
        {
            RequireBound(nameof(ShowBack));

            _image.sprite = _catalog.CardBack;
            _image.color = Opaque;
            _image.enabled = true;
            _shownIndex = null;
            PlayFlip(FrontToBackSeconds, holdSecondsAfter: 0f);
        }

        /// <summary>
        /// Plays a scale-based flip of the card's RectTransform over <paramref name="seconds"/>. The
        /// content is already correct by the time this runs (see ShowCard/ShowBack above), so this
        /// only ever animates presentation, never state.
        /// </summary>
        private void PlayFlip(float seconds, float holdSecondsAfter)
        {
            if (_flipRoutine != null) StopCoroutine(_flipRoutine);
            _flipRoutine = StartCoroutine(FlipRoutine(seconds, holdSecondsAfter));
        }

        private IEnumerator FlipRoutine(float seconds, float holdSecondsAfter)
        {
            var rect = _image.rectTransform;
            float elapsed = 0f;
            while (elapsed < seconds)
            {
                elapsed += Time.deltaTime;
                float t = Mathf.Clamp01(elapsed / seconds);
                // Eased scale-x sweep: 0 (edge-on, card looks like a vertical line) to 1 (full
                // width), which reads as a flip since the correct face is already showing.
                float eased = Mathf.Sin(t * Mathf.PI * 0.5f);
                rect.localScale = new Vector3(eased, 1f, 1f);
                yield return null;
            }
            rect.localScale = Vector3.one;

            OnFlipAnimationComplete();

            if (holdSecondsAfter > 0f)
                yield return new WaitForSeconds(holdSecondsAfter);

            _flipRoutine = null;
        }

        /// <summary>
        /// Fires the instant the visual flip settles at full scale - the explicit "animation
        /// complete" callback the read-hold above runs after. A hook only for now: nothing
        /// downstream subscribes yet, but it keeps "after the animation completes" a real, named
        /// event rather than an implicit point in the loop above.
        /// </summary>
        private void OnFlipAnimationComplete()
        {
        }

        /// <summary>
        /// The tint a drawn card is given, and the reason this class writes a colour at all.
        ///
        /// Fix round 1, and it was visible to nobody because every test in this project observes
        /// CurrentCardIndex / IsShowingBack rather than pixels. BuildMainGameScene.CardSlot ships
        /// every card Image with a PLACEHOLDER tint - white at alpha 0.10 - so an unassigned slot
        /// reads as a faint card-shaped rectangle. Nothing anywhere then set it back: grep for
        /// ".color" across Assets/Scripts found no assignment at all. So the saved scene's
        /// ScreenRefs.CardImage (MainGame.unity, m_Color a: 0.1) drew EVERY card of EVERY trial at
        /// ten percent opacity, over a 0.09/0.10/0.13 background. The card the whole instrument
        /// asks the patient to hold in working memory was very nearly invisible.
        ///
        /// Written here rather than baked into the scene because this is the one place that puts a
        /// card on screen: a scene-side fix would be undone by the next unrelated slot added with
        /// the placeholder tint, and would not travel to any other Image this view is ever bound
        /// to.
        /// </summary>
        private static readonly Color Opaque = Color.white;

        private void RequireBound(string caller)
        {
            if (Bound) return;

            throw new InvalidOperationException(
                $"CardView.{caller}() called with no live Image or catalogue (Image=" +
                (_image == null ? "null" : "ok") + ", catalog=" +
                (_catalog == null ? "null" : "ok") + "). Call Bind() first. Returning quietly here " +
                "would leave the trial running its phases on time with nothing on screen.");
        }
    }
}
