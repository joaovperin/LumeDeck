# LumeDeck

Launcher para ferramentas de IA no Windows. A biblioteca abre apps, CLIs e endereços web. O monitor exibe CPU, memória e VRAM. A bandeja dá acesso aos mesmos atalhos com a janela fechada.

[Site e demonstração interativa](https://joaovperin.github.io/LumeDeck/) · [Baixar para Windows x64](https://github.com/joaovperin/LumeDeck/releases/latest/download/LumeDeck-windows-x64.exe)

## Executar

Windows 10 ou 11 x64 com .NET Framework 4.8. O executável é portátil. A compilação usa o C# do Windows e WPF, sem pacotes externos ou privilégios administrativos.

```powershell
.\build.ps1
.\bin\LumeDeck.exe
```

Para iniciar na bandeja, use `LumeDeck.exe --tray`. Abrir o executável outra vez restaura a janela existente. Fechar ou minimizar oculta a interface. Use **Sair** no ícone da bandeja para terminar o processo. O programa não instala um serviço nem se cadastra na inicialização do Windows.

## Biblioteca

O catálogo inclui Basalt Desktop, Strata, Ollama, ComfyUI, LM Studio, llama.cpp, Docker Model Runner, InvokeAI e outros aplicativos. O [guia de integrações](docs/integracoes.md) explica como localizar cada ferramenta e qual serviço controla a memória.

- Na primeira execução, a detecção local verifica Aplicativos do Windows, menu Iniciar, pastas de instalação, PATH e processos da sessão. Também consulta as interfaces locais de Open WebUI, InvokeAI e llama.cpp. Ela cria a lista de atalhos sem executar os destinos.
- Use **Detectar apps** para revisar descobertas posteriores. **Adicionar** aceita executáveis, atalhos, arquivos CMD/BAT e links HTTP(S). Use **•••** para mover, editar ou remover um atalho. A remoção pede confirmação e preserva o aplicativo instalado.
- Em **Adicionar → Apps em execução**, busque por nome e filtre por **Todos**, **Com janela** ou **Segundo plano**. A lista lê os executáveis acessíveis da sessão atual ao abrir ou atualizar. Processos do mesmo caminho aparecem juntos e basta um ter janela principal para o grupo aparecer em **Com janela**. A seleção preenche o caminho sem copiar argumentos do processo. Confira o atalho antes de clicar em **Salvar**.
- Para uma ferramenta de terminal, escolha o executável ou script, use a categoria Terminal e informe uma pasta de trabalho. Se não informar a pasta, o launcher usa o diretório pessoal. Uma CLI que encerra logo após a execução pode fechar a janela do console.
- Execute apenas atalhos e argumentos confiáveis. Clicar em um app o abre imediatamente. O launcher não solicita elevação.

## Configuração

A engrenagem permite abrir `%LOCALAPPDATA%\LumeDeck\apps.json` no Bloco de Notas e recarregar as alterações. Veja [o exemplo sem dados pessoais](apps.example.json). A ordem do array é a ordem na tela. Cada item usa `name` e `target`, com `group`, `folder` e `arguments` opcionais. Variáveis como `%LOCALAPPDATA%` são aceitas no caminho. Apps empacotados usam `store:FamiliaDoPacote!App`.

O programa grava mudanças da interface por substituição atômica e mantém a versão anterior em `apps.json.bak`. JSON inválido bloqueia novas gravações até a correção e recarga. Evite incluir credenciais em argumentos. Não envie o JSON pessoal ou capturas reais em issues públicas.

## Recursos e descarregamento

A janela visível lê CPU e RAM pelas APIs do Windows a cada dois segundos. A primeira GPU NVIDIA usa NVML do sistema. Onde ela não estiver disponível, o app tenta exibir os bytes de memória dedicada em uso no adaptador mais ocupado pelo contador do Windows. Nesse caso, o percentual pode ficar indisponível. Os gráficos usam amostras locais e a coleta é suspensa na bandeja. O processo continua residente em memória.

**Liberar VRAM** faz consultas locais sob demanda. Marque os itens, clique em **Revisar** e confirme **Descarregar**. O app não encerra processos, não apaga arquivos e não altera drivers.

Use **Ver serviços consultados** para expandir os resultados por serviço. As portas aparecem em uma lista nas configurações. O botão **GitHub** abre o repositório no navegador.

O painel também destaca aplicativos com uso estimado acima de 50% da VRAM de uma mesma placa. A consulta ocorre somente ao abrir **Liberar VRAM**. O LumeDeck usa a estimativa de memória local do Windows (`LocalUsage`) por processo e por placa identificada via DXGI. O app agrupa processos do mesmo executável e descarta totais que ultrapassem a capacidade da placa. A partir da versão 1.0.8, o diagnóstico por aplicativo dispensa o contador `DedicatedUsage`, que pode apresentar valores inflados. O painel não encerra processos. Drivers, recursos compartilhados e [limitações dos contadores do Windows](https://learn.microsoft.com/troubleshoot/windows-client/performance/gpu-process-memory-counters-report-wrong-value) podem afetar a estimativa. Se o sistema não fornecer dados por aplicativo, o painel avisa.

| Serviço | Endereço local | Ação |
| --- | --- | --- |
| Ollama | Porta 11434 | Lista os [modelos carregados](https://docs.ollama.com/api/ps) e solicita saída com `keep_alive: 0` |
| Strata Desktop | Porta automática | Localiza o host do desktop e usa a API interna de instâncias. Uma atualização pode mudar essa API |
| Basalt Desktop | Porta do Manager | Consulta `/v1/status` e envia [`POST /v1/unload`](https://github.com/jesdga95/basalt/blob/main/docs/configuration/models.md) com o nome do modelo escolhido. Mantém o servidor disponível. |
| ComfyUI | Porta 8188 | Verifica a fila antes da confirmação e de novo antes de solicitar [liberação do cache](https://github.com/Comfy-Org/ComfyUI/blob/master/server.py) |
| LM Studio | Porta 1234 | Descarrega uma instância da API REST v1 |
| llama.cpp | Porta 8080 | Descarrega um modelo residente no modo router |
| Docker Model Runner | Porta 12434 | Usa a API TCP local para selecionar o modelo e o backend |
| InvokeAI | Porta 9090 | Limpa os modelos fora de uso do cache de RAM e VRAM se a fila padrão estiver vazia |

Para alterar portas, edite `ollamaPort`, `comfyPort`, `strataPort`, `lmStudioPort`, `llamaPort`, `dockerModelPort`, `invokePort` e `openWebUIPort` no JSON. Zero ativa a descoberta do Strata. As consultas de modelos são limitadas a 127.0.0.1, sem proxy ou redirecionamentos. O ComfyUI oferece o cache inteiro e não informa quais pesos estão residentes nessa consulta. Uma fila pode mudar entre verificação e envio. Em outros motores uma geração pode ser interrompida. O próprio sistema e outros apps também ocupam VRAM. O resultado não garante uma quantidade de memória livre.

### Basalt Desktop

Use **Detectar apps** para adicionar o atalho em um perfil existente. O botão **Liberar VRAM** funciona mesmo sem atalho. A integração foi testada com o motor 0.11.0 instalado pelo Manager no Windows. O LumeDeck lê `engine_port` em `%LOCALAPPDATA%\Basalt\Manager\manager.json`, verifica o processo responsável pela porta local e usa a chave do arquivo `engine.key` somente para a consulta autenticada e o descarregamento. A chave fica fora do JSON do launcher. Instalações avulsas ou em outro computador ficam fora da descoberta.

Ao abrir o painel, só aparecem os modelos carregados e acordados. Se o serviço indicar trabalho em andamento, espere e consulte novamente. Depois da confirmação, o LumeDeck confere a lista, solicita o descarregamento e verifica o resultado. O Basalt pode recarregar os pesos na próxima requisição.

## Desenvolvimento

```powershell
.\build.ps1 -Test
```

Os testes verificam configuração, ordenação, detecção, leitura de sensores e renderização. As consultas aos motores reais são somente de leitura. Descarregamentos usam um transporte simulado. As imagens de diagnóstico ficam em `bin` e podem mostrar apps e hardware locais. A integração contínua empacota apenas o executável de produção.

O código está em `src`. O ícone pode ser regenerado com `assets\GenerateIcon.ps1`. Para distribuir uma versão, use somente o executável compilado. O repositório não inclui configurações reais ou telemetria.

## Versões e atualizações

O executável de release para Windows x64 consulta os metadados da última versão estável de [joaovperin/LumeDeck](https://github.com/joaovperin/LumeDeck/releases) na abertura e a cada seis horas. Veja a versão no título, nas configurações e no menu da bandeja. Use **Verificar atualizações** nas configurações ou na bandeja para consultar agora. A partir da 1.0.3, o aviso pode ser ignorado. Somente **Atualizar e reiniciar** baixa e instala a nova versão. Se houver uma tarefa em andamento ou alterações externas no JSON, conclua a tarefa ou recarregue o arquivo e tente novamente. As versões anteriores ainda podem instalar a 1.0.3 automaticamente.

O cliente exige HTTPS, nome, tamanho, versão interna, arquitetura e o SHA-256 fornecido pelo GitHub. A distribuição confia no repositório e no GitHub. O projeto ainda não usa assinatura Authenticode. Sem rede, com limites da API ou sem acesso de escrita, o aplicativo mantém a instalação atual. Use uma pasta gravável pelo usuário. O executável anterior fica ao lado do atual com sufixo `.bak`. Se o novo processo encerrar antes de confirmar a inicialização, o auxiliar tenta restaurar o anterior e registra a versão em `.failed`. Para recuperação manual, encerre o app pela bandeja, preserve a cópia atual e restaure o backup para o nome original. Em caso de demora o auxiliar não encerra um processo ativo.

Para testar isoladamente, abra com `--portable` em uma pasta separada. O perfil ficará na subpasta `profile`. Os builds locais comuns e os testes não consultam o GitHub. Use `.\build.ps1 -Release` para habilitar o canal. O workflow publica o arquivo LumeDeck-windows-x64.exe após testes e verificação do rascunho. Incremente VERSION a cada push na main e mantenha RELEASE.md atualizado.

Para validar o HTTPS do executável, rode `.\tests\CheckRelease.ps1 -Executable .\bin\LumeDeck.exe -ExpectedTag v1.0.5` após o build de release. Substitua a tag pela última estável publicada. O teste executa o binário em um processo próprio com `--verify-update-check`, confere os metadados do artefato e encerra sem mostrar a interface, alterar o perfil ou baixar atualizações. O fluxo de publicação repete o teste com o arquivo verificado do rascunho. A primeira publicação de um canal sem releases anteriores não tem uma tag para comparar.

### Iniciar com o Windows

Na engrenagem, marque **Iniciar com o Windows** para abrir na bandeja no login. A opção começa desligada e cria o atalho LumeDeck.lnk na pasta Inicializar do usuário atual. Se ele apontar para outra instalação, use **Substituir atalho**, confira os dois destinos e confirme. Cancelar mantém o atalho anterior. Desmarcar remove somente o atalho desta instalação.

**Liberar VRAM** mostra uma barra animada enquanto consulta os serviços e envia os pedidos confirmados. Ao ocultar a janela a animação é suspensa.

**Recuperação de versões anteriores à 1.0.6.** Se a consulta falhar, baixe o executável x64 da [release estável](https://github.com/joaovperin/LumeDeck/releases/latest), use **Sair** na bandeja e guarde uma cópia do executável atual. Coloque o novo arquivo no mesmo local e com o mesmo nome. Preserve a pasta de perfil e os argumentos do atalho. Volte a abrir e use **Verificar atualizações**. A partir da 1.0.6 o executável declara .NET Framework 4.8 e usa o TLS do Windows sem precisar de um arquivo de configuração auxiliar.
