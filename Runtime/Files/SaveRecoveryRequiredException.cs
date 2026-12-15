using System.IO;

namespace Mwm.Persistence.Files
{
    public sealed class SaveRecoveryRequiredException : IOException
    {
        public SaveRecoveryRequiredException(string message, System.Exception inner = null) : base(message, inner) { }
    }
}
