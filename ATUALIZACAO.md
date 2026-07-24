# Fluxo de atualização

Sempre que for solicitada uma atualização do plugin, considerar o pedido como uma atualização completa. Não basta compilar: a versão, a DLL do site, a instalação do jogo e os arquivos de download devem ficar alinhados.

## Checklist obrigatório

1. Implementar e revisar a alteração no código.
2. Incrementar a versão em todos os pontos atuais:
   - `Plugin.cs` → `PluginVersion`;
   - `BossRespawnOverlay.csproj` → `Version`, `AssemblyVersion` e `FileVersion`;
   - versão atual exibida em `README.md`, `DOCUMENTACAO.md` e `index.html`.
3. Compilar a Release e gerar o backup versionado:

   ```powershell
   dotnet build .\BossRespawnOverlay.csproj -c Release `
     -p:VRisingDir="C:\Program Files (x86)\Steam\steamapps\common\VRising" `
     -p:DeployPlugin=false
   ```

   A DLL resultante fica em `bin/Release/BossRespawnOverlay.dll` e o backup em `_backups/BossRespawnOverlay-<versao>.dll`.

4. Atualizar a DLL distribuída pelo site:

   ```powershell
   Copy-Item .\bin\Release\BossRespawnOverlay.dll .\BossRespawnOverlay.dll -Force
   Get-FileHash .\BossRespawnOverlay.dll -Algorithm SHA256
   ```

   Substituir no `index.html` a versão e o SHA-256 exibidos. O link principal do site sempre aponta para `BossRespawnOverlay.dll` na raiz.

5. Atualizar o source distribuído pelo site. O arquivo atual usa RAR5 e contém o projeto e o código principal:

   ```powershell
   & 'C:\Program Files\WinRAR\Rar.exe' a -ma5 -m3 -ep1 .\source.rar `
     .\BossRespawnOverlay.csproj .\Plugin.cs
   ```

   Se houver release versionada no site, criar também as cópias em `releases/` com a versão correspondente.

6. Atualizar a instalação local do jogo, com o jogo fechado para evitar arquivo bloqueado:

   ```powershell
   Copy-Item .\BossRespawnOverlay.dll `
     "C:\Program Files (x86)\Steam\steamapps\common\VRising\BepInEx\plugins\BossRespawnOverlay.dll" `
     -Force
   ```

   Essa etapa pode exigir autorização de escrita fora da pasta do projeto.

7. Validar os três destinos da DLL:
   - `BossRespawnOverlay.dll` na raiz do projeto/site;
   - `bin/Release/BossRespawnOverlay.dll`;
   - `VRising/BepInEx/plugins/BossRespawnOverlay.dll`.

   Todos devem ter a mesma versão do assembly, tamanho e SHA-256. Confirmar também que a compilação terminou com zero erros e que `git diff --check` não encontrou problemas.

8. Atualizar o histórico e as instruções do site/documentação quando o comportamento ou a configuração mudar. Conferir se não ficaram links ou textos apontando para a versão anterior.

## Publicação do site

Alterar `index.html` e a DLL na raiz atualiza o site local do repositório. Para refletir no site público da Vercel, ainda é necessário publicar o repositório pelo fluxo de deploy configurado. A publicação pública não deve ser presumida apenas porque os arquivos locais foram alterados.

## Resultado esperado

Ao final, a versão nova deve aparecer no plugin, no projeto, no README, na documentação e no site; a DLL distribuída e a DLL instalada no jogo devem ser a mesma build; e deve existir um backup versionado para rollback.
