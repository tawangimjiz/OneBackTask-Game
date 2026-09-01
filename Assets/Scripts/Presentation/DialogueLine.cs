using System;

namespace OneBack.Presentation
{
    /// <summary>One dialogue-box beat: who's speaking, which portrait to show, and the line.</summary>
    public readonly struct DialogueLine : IEquatable<DialogueLine>
    {
        public string Speaker { get; }
        public string PortraitKey { get; }
        public string Text { get; }

        public DialogueLine(string speaker, string portraitKey, string text)
        {
            Speaker = speaker ?? throw new ArgumentNullException(nameof(speaker));
            PortraitKey = portraitKey ?? throw new ArgumentNullException(nameof(portraitKey));
            Text = text ?? throw new ArgumentNullException(nameof(text));
        }

        public bool Equals(DialogueLine other) =>
            Speaker == other.Speaker && PortraitKey == other.PortraitKey && Text == other.Text;

        public override bool Equals(object obj) => obj is DialogueLine other && Equals(other);

        public override int GetHashCode() => HashCode.Combine(Speaker, PortraitKey, Text);
    }
}
