using AddonLook;

namespace UserTeamRoleInspector
{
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

        /// <summary>The user goes on.</summary>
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
