using System.Security.Cryptography;

namespace DigyVerif.Revit;

/// <summary>Chiffrement de Windows (DPAPI), lié au compte Windows de la personne.</summary>
internal sealed class CoffreWindows : ICoffre
{
    private static readonly byte[] Sel = "DigyVerif.Revit"u8.ToArray();

    public byte[] Fermer(byte[] clair) => ProtectedData.Protect(clair, Sel, DataProtectionScope.CurrentUser);

    public byte[] Ouvrir(byte[] ferme) => ProtectedData.Unprotect(ferme, Sel, DataProtectionScope.CurrentUser);
}
