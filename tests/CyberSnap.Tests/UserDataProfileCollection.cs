namespace CyberSnap.Tests;

/// <summary>
/// Tests that move the CYBERSNAP_USER_DATA_DIR override touch process-wide
/// state, so they run in one collection instead of in parallel.
/// </summary>
[CollectionDefinition("UserDataProfile")]
public class UserDataProfileCollection
{
}
