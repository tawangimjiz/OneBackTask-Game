using System;
using UnityEngine;
using UnityEngine.EventSystems;

namespace OneBack.Presentation
{
    /// <summary>
    /// Raises an event on press ONSET (pointer-down), which is the edge a reaction time is
    /// measured from. Button.onClick is the wrong edge for this instrument.
    ///
    /// WHY NOT Button.onClick. uGUI's Button raises onClick from OnPointerClick, i.e. on
    /// pointer-UP, and only when the release lands back over the same target
    /// (Button.OnPointerClick -> Press() -> m_OnClick.Invoke()). Two consequences that matter for
    /// a clinical measure rather than for a game:
    ///
    ///   - Every RT would carry the patient's PRESS DURATION as additive noise. Press duration is
    ///     a motor variable, not a working-memory one, so it contaminates exactly the d-prime/RT
    ///     pairing the instrument exists to produce.
    ///   - A finger that slides off the target mid-press produces NO onClick at all, and the
    ///     scorer records an omission the patient never committed. Spec 8.2's stated reason for
    ///     the oversized targets is that "tremor is common in this population" - this is that
    ///     same failure mode arriving through the event model instead of through the layout.
    ///
    /// The Button stays on the same GameObject and keeps doing its job: the pressed/highlighted
    /// colour tint, which is the patient's confirmation that the tap landed. Its onClick is
    /// deliberately left unsubscribed. Do not "tidy" the Button away, and do not move response
    /// timing onto onClick.
    ///
    /// This is a SEAM, not the timing logic. It carries no clock and no state on purpose: Task 12
    /// owns when the clock starts and stops, and which presses are accepted.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class PressOnsetTarget : MonoBehaviour, IPointerDownHandler
    {
        /// <summary>
        /// Fired the moment the pointer goes down on this target, before any release. The
        /// argument is the component itself so one handler can serve several targets.
        /// </summary>
        public event Action<PressOnsetTarget> Pressed;

        public void OnPointerDown(PointerEventData eventData)
        {
            Pressed?.Invoke(this);

            // AFTER the press is forwarded, deliberately: Sfx.PlayTap schedules playback and
            // returns immediately (PlayOneShot never blocks), but this ordering means nothing here
            // can ever precede whatever is reading the RT clock off this same event.
            Sfx.PlayTap();
        }

        /// <summary>Test seam: raises <see cref="Pressed"/> without a real pointer-down event.</summary>
        internal void RaisePressedForTests() => Pressed?.Invoke(this);
    }
}
