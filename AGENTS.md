# Publicação do LumeDeck

Cada push na main exige uma versão SemVer maior em VERSION, testes e uma release do mesmo commit. Use uma única versão para o executável, o manifesto, a interface e a tag vX.Y.Z. Não reutilize uma versão publicada, altere assets estáveis ou inclua dados de perfil no repositório.

Execute .\build.ps1 -Test e .\build.ps1 -Release antes de enviar. O workflow publica um rascunho após validar o arquivo e o SHA do evento. Acompanhe o resultado no GitHub. O canal de atualização é joaovperin/LumeDeck, somente releases estáveis, Windows x64.
