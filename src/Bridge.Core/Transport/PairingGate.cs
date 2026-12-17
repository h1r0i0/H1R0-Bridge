using System.Security.Cryptography;

namespace Bridge.Core.Transport;

// Local-only state machine. No listener, TLS, device authentication or permission grant.
// Future transport must supply a verified peer-key fingerprint; this class does not verify a peer.
public sealed record PairingClaim(Guid Id,string PeerKeySha256);
public sealed class PairingGate(TimeProvider? clock=null)
{
    private readonly TimeProvider time=clock??TimeProvider.System;
    private readonly object sync=new();
    private byte[]? invitationHash;
    private PairingClaim? pending;
    private long started;
    private TimeSpan ttl;
    private int failures;
    private const int MaxFailures=8;
    private static bool CanonicalHex(string? value)=>value is {Length:64} && value.All(c=>c is >= '0' and <= '9' or >= 'a' and <= 'f');
    private void Clear()
    {
        if(invitationHash!=null)CryptographicOperations.ZeroMemory(invitationHash);
        invitationHash=null;pending=null;failures=0;
    }
    private bool Expired()=>time.GetElapsedTime(started)>=ttl;
    public string CreateLocal(TimeSpan duration)
    {
        if(duration<=TimeSpan.Zero||duration>TimeSpan.FromMinutes(2))throw new ArgumentOutOfRangeException(nameof(duration));
        lock(sync){
            Clear();
            byte[] secret=RandomNumberGenerator.GetBytes(32);
            try{invitationHash=SHA256.HashData(secret);started=time.GetTimestamp();ttl=duration;return Convert.ToHexStringLower(secret);}
            finally{CryptographicOperations.ZeroMemory(secret);}
        }
    }
    public PairingClaim? TryClaim(string? invitation,string? verifiedPeerKeySha256)
    {
        lock(sync){
            if(invitationHash==null)return null;
            if(Expired()){Clear();return null;}
            if(!CanonicalHex(invitation)||!CanonicalHex(verifiedPeerKeySha256)){
                if(++failures>=MaxFailures)Clear();return null;
            }
            byte[] secret=Convert.FromHexString(invitation!);byte[] supplied=SHA256.HashData(secret);
            CryptographicOperations.ZeroMemory(secret);
            bool matches;
            try{matches=CryptographicOperations.FixedTimeEquals(invitationHash,supplied);}
            finally{CryptographicOperations.ZeroMemory(supplied);}
            if(!matches){if(++failures>=MaxFailures)Clear();return null;}
            // Consume the invitation immediately; one successful claim only.
            Clear();
            pending=new PairingClaim(Guid.NewGuid(),verifiedPeerKeySha256!);
            return pending;
        }
    }
    // Called ONLY by the future local owner UI after out-of-band fingerprint comparison.
    // True records a one-time approval result, not a session or authorization credential.
    public bool ApproveLocal(Guid id,string? verifiedPeerKeySha256)
    {
        lock(sync){
            if(pending==null)return false;
            if(Expired()){Clear();return false;}
            if(pending.Id!=id||pending.PeerKeySha256!=verifiedPeerKeySha256)return false;
            Clear();return true;
        }
    }
    public void RevokeLocal(){lock(sync)Clear();}
}
