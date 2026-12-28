using System;

namespace FrcRl.Online
{
    /// <summary>Something went wrong that the player should read about. The message is shown as it is.</summary>
    public class OnlineException : Exception
    {
        public OnlineException(string words) : base(words) { }
    }
}
