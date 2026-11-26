using Game.Framework.Storage;

namespace Game.HotUpdate.Client
{
    public sealed class LocalJourneyStore : ILocalJourneyStore
    {
        private const string FileName = "local-journey.json";

        public LocalJourneyData Load()
        {
            return LocalStorage.Exists(FileName) ? LocalStorage.LoadJson<LocalJourneyData>(FileName) : null;
        }

        public void Save(LocalJourneyData value)
        {
            LocalStorage.SaveJson(FileName, value);
        }
    }
}
