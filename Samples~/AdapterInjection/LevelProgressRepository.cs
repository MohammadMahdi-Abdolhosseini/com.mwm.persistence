using System;
using System.Threading;
using System.Threading.Tasks;

namespace Mwm.Persistence.Samples
{
    public sealed class LevelProgress
    {
        public int Stars { get; set; }
        public bool Completed { get; set; }
    }

    public sealed class LevelProgressRepository
    {
        private const string ProgressDocumentName = "level_progress";
        private const string LevelKeyPrefix = "level_";

        private readonly ISaveStore saves;

        public LevelProgressRepository(ISaveStore saves)
        {
            this.saves = saves ?? throw new ArgumentNullException(nameof(saves));
        }

        public async Task<LevelProgress> LoadAsync(int level, CancellationToken cancellationToken = default)
        {
            var result = await saves.LoadAsync<LevelProgress>(GetAddress(level), cancellationToken);
            return result.Value ?? new LevelProgress();
        }

        public Task SaveAsync(int level, LevelProgress progress, CancellationToken cancellationToken = default)
        {
            if (progress == null)
                throw new ArgumentNullException(nameof(progress));

            return saves.SaveAsync(GetAddress(level), progress, cancellationToken);
        }

        public Task<bool> ResetAsync(int level, CancellationToken cancellationToken = default) =>
            saves.DeleteAsync(GetAddress(level), cancellationToken);

        private static SaveAddress GetAddress(int level) =>
            new SaveAddress(ProgressDocumentName, FormattableString.Invariant($"{LevelKeyPrefix}{level}"));
    }
}
