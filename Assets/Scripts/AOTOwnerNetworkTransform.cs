using Unity.Netcode.Components;

/// <summary>Lets each player's owning client publish its own movement to the host.</summary>
public sealed class AOTOwnerNetworkTransform : NetworkTransform
{
    protected override bool OnIsServerAuthoritative() => false;
}
