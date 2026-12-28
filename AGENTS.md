# Publicação do LumeDeck

Cada push na main exige uma versão SemVer maior em VERSION, testes e uma release do mesmo commit. Use uma única versão para o executável, o manifesto, a interface e a tag vX.Y.Z. Não reutilize uma versão publicada, altere assets estáveis ou inclua dados de perfil no repositório.

Execute .\build.ps1 -Test e .\build.ps1 -Release antes de enviar. O workflow publica um rascunho após validar o arquivo e o SHA do evento. Acompanhe o resultado no GitHub. O canal de atualização é joaovperin/LumeDeck, somente releases estáveis, Windows x64.

As consultas automáticas e manuais só verificam metadados. Preserve o botão de verificação, a versão no menu da bandeja e a escolha explícita de baixar, instalar e reiniciar. Fechar ou ignorar o aviso mantém a versão instalada.

O GitHub Pages publica a pasta docs da main. Mantenha a versão de docs/index.html alinhada a VERSION, use apenas dados fictícios na demonstração e confira o link para o executável estável.

Mantenha o TargetFramework do executável em .NET Framework 4.8. Após o build de release, execute .\tests\CheckRelease.ps1 com -Executable .\bin\LumeDeck.exe e -ExpectedTag apontando para a tag estável atual. Repita com o executável baixado do rascunho antes da publicação. Carregar a assembly no PowerShell pode mascarar falhas de TLS. O teste precisa rodar o próprio EXE em processo separado, sem arquivo .config auxiliar ou token do publicador.
