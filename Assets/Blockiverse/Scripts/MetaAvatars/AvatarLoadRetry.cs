using Oculus.Avatar2;

namespace Blockiverse.MetaAvatars
{
    /// <summary>One bounded retry budget per avatar identity, including the mirror.</summary>
    public struct AvatarLoadRetry
    {
        static readonly float[] Delays = { 2f, 4f, 8f, 16f, 30f, 60f };
        public int Count { get; private set; }
        public float NextAttempt { get; private set; }
        public bool Stopped => float.IsPositiveInfinity(NextAttempt);
        public bool CanAttempt(float now) => !Stopped && now >= NextAttempt;

        public bool Schedule(float now, CAPI.ovrAvatar2LoadRequestFailure failure, long responseCode)
        {
            if (Stopped || Count >= Delays.Length || responseCode is 403 or 404 ||
                failure is CAPI.ovrAvatar2LoadRequestFailure.NoAssetProfile
                    or CAPI.ovrAvatar2LoadRequestFailure.MissingAvatar
                    or CAPI.ovrAvatar2LoadRequestFailure.MismatchedLoadFilters)
            {
                NextAttempt = float.PositiveInfinity;
                return false;
            }

            NextAttempt = now + Delays[Count++];
            return true;
        }
    }
}
