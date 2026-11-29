# Push

`Kootam.Push.Abstractions` defines `IPushSender`, `PushMessage`, and `IDeviceTokenStore`. `Kootam.Push.Fcm` sends through the FCM HTTP v1 API and includes an in-memory token store for samples and tests.

```json
{
  "Fcm": {
    "Mode": "Log",
    "ProjectId": "your-project",
    "ServiceAccountJson": ""
  }
}
```

`Mode` `Log` writes the title and body length and does not call Google. `Mode` `Fcm` signs a service-account JWT, exchanges it for a bearer token, and posts to `https://fcm.googleapis.com/v1/projects/{ProjectId}/messages:send`. A `404` or a body that names `UNREGISTERED` or an invalid registration token removes that token through `IDeviceTokenStore.RemoveTokenAsync`.

```csharp
services.AddKootamPush(configuration);
await tokens.RegisterAsync(userId, deviceId, deviceToken);
await sender.SendAsync(new PushMessage(deviceToken, "Listing published", "A new listing is live."));
```
