namespace Game
{
    public sealed partial class GameEntry
    {
        internal System.Threading.Tasks.Task<HotUpdateResult> StartupTask => startup;
    }
}
