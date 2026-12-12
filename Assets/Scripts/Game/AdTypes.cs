namespace Game.Ads
{
    public enum AdFormat
    {
        Rewarded,
        Interstitial
    }

    public enum AdResult
    {
        Succeeded,
        Unavailable,
        NotReady,
        Busy,
        Cancelled,
        TimedOut,
        Failed,
        NoFill
    }

    public readonly struct AdReward
    {
        public string ShowId { get; }
        public string Label { get; }
        public double Amount { get; }

        public AdReward(string showId, string label, double amount)
        {
            ShowId = showId;
            Label = label;
            Amount = amount;
        }
    }
}
