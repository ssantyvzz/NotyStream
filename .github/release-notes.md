## Downloads

| File | When to choose it |
|---|---|
| `NotyStream-{{VERSION}}-win-x64.zip` | Lightweight. Requires the [.NET 10 Desktop Runtime](https://dotnet.microsoft.com/download). |
| `NotyStream-{{VERSION}}-win-x64-standalone.zip` | Standalone: includes .NET, nothing to install. Much larger. |

**Requirements:** Windows 10 version 2004 (build 19041) or later.

**Descargas:** el paquete ligero necesita el .NET 10 Desktop Runtime; el autónomo (`-standalone`) lo incluye y pesa bastante más.

## Verify your download

SHA-256:

```
{{SHA256SUMS}}
```

In PowerShell: `Get-FileHash .\NotyStream-{{VERSION}}-win-x64.zip -Algorithm SHA256`

The packages are built by GitHub Actions from this tag. You can check the build provenance with the GitHub CLI:

```
gh attestation verify .\NotyStream-{{VERSION}}-win-x64.zip --repo {{REPO}}
```

> Windows SmartScreen may warn about the app because it is not code-signed yet: **More info → Run anyway**.
> SmartScreen puede avisar porque la app aún no está firmada digitalmente: **Más información → Ejecutar de todas formas**.

