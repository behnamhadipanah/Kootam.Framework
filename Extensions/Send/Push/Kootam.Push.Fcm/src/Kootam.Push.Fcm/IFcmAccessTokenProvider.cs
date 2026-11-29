namespace Kootam.Push.Fcm;

/// <summary>Supplies the bearer token used by the FCM HTTP v1 API.</summary>
public interface IFcmAccessTokenProvider
{
    Task<string> GetAccessTokenAsync(CancellationToken cancellationToken = default);
}
