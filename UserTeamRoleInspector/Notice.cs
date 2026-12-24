using AddonLook;

namespace UserTeamRoleInspector
{
    /// <summary>
    /// What the line below the sentence says. The result of an export stays until the next load or export, an error
    /// until the next thing that is read. A hint only stands in front of it, so a click on a button that can't work yet
    /// doesn't cost the user their result.
    /// </summary>
    internal sealed class Notice
    {
        private readonly MessageLine _line;
        private (Tone Tone, string Text)? _current;

        public Notice(MessageLine line) => _line = line;

        public void Say(Tone tone, string text)
        {
            _current = (tone, text);
            _line.Say(tone, text);
        }

        /// <summary>What is missing before a button can do something.</summary>
        public void Hint(string text) => _line.Say(Tone.Info, text);

        /// <summary>The user goes on, so neither a hint nor an error is needed any more.</summary>
        public void GoOn()
        {
            if (_current is var (tone, text) && tone == Tone.Done) _line.Say(tone, text);
            else Clear();
        }

        public void Clear()
        {
            _current = null;
            _line.Visible = false;
        }
    }
}
