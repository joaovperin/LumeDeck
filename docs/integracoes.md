# Integrações do LumeDeck

Após atualizar, use **Detectar apps**, revise os caminhos e selecione o que deseja adicionar. Seus atalhos existentes são preservados. Para uma instalação portátil, abra o programa antes da busca ou escolha **Adicionar → Apps em execução**. Também é possível escolher o arquivo diretamente.

**Liberar VRAM** funciona mesmo sem um atalho. Ele consulta serviços em execução em `127.0.0.1`. Revise a seleção e confirme antes de descarregar. Uma solicitação posterior pode recarregar o modelo.

## Serviços com liberação de memória

| Serviço | Como abrir | O que o LumeDeck pode liberar |
| --- | --- | --- |
| [LM Studio](https://lmstudio.ai/docs/developer/rest/list) | Aplicativo de desktop. Inicie o servidor local para gerenciar modelos. | A API REST v1 lista as instâncias carregadas. O LumeDeck envia apenas o [identificador da instância selecionada](https://lmstudio.ai/docs/developer/rest/unload). |
| [llama.cpp](https://github.com/ggml-org/llama.cpp/blob/master/tools/server/README.md) | Se detectar o servidor ativo, abre a interface local. Se encontrar apenas `llama-server.exe`, cria um atalho com host local e porta configurada. Revise os argumentos se usar um perfil próprio. | Requer modo router. Confere `/props` e o estado `loaded` em `/models` antes de solicitar `/models/unload?wait=1`. O servidor de modelo único fica fora do painel. |
| [Docker Model Runner](https://docs.docker.com/ai/model-runner/) | Abre o Docker Desktop quando a instalação inclui o plugin de modelos. | Exige acesso TCP local às [rotas de gerenciamento](https://github.com/docker/model-runner/blob/main/cmd/cli/desktop/desktop.go) `/engines/ps` e `/engines/unload`. Seleciona modelo e backend, sem acionar a CLI ou parar contêineres. Se algum modelo estiver em uso ou carregando, espere antes de tentar novamente. |
| [InvokeAI](https://v6.invoke.ai/download/) | Interface local ativa, launcher ou `invokeai-web.exe`. | Com a [fila padrão](https://github.com/invoke-ai/InvokeAI/blob/main/invokeai/app/api/routers/session_queue.py) vazia, solicita a [limpeza do cache](https://github.com/invoke-ai/InvokeAI/blob/main/invokeai/app/api/routers/model_manager.py) de RAM e VRAM. A ação abrange todos os modelos desbloqueados. O resultado informa a quantidade removida e eventuais recusas da GPU. |

Esses quatro conectores usam APIs locais sem credenciais. Servidores protegidos, versões sem as rotas necessárias ou serviços desligados podem aparecer como indisponíveis. Mantenha a autenticação e as restrições de rede da instalação. A descoberta de um executável não garante que seu servidor esteja ativo.

## Atalhos e interfaces

| Aplicativo | Detecção e memória |
| --- | --- |
| [Stability Matrix](https://github.com/LykosAI/StabilityMatrix/blob/main/docs/package-manager/supported-packages.md) | Procura o gerenciador instalado ou em execução. Se iniciar o ComfyUI, libere o cache pelo item ComfyUI na porta configurada. |
| [Cherry Studio](https://github.com/CherryHQ/cherry-studio) | Procura o cliente instalado. Para modelos locais, selecione o provedor responsável pelos pesos, como Ollama ou LM Studio. |
| [Open WebUI](https://docs.openwebui.com/getting-started/quick-start/) | Procura a interface ativa na porta 3000 e tenta 8080 se a configuração estiver no padrão. Também reconhece o executável de desktop e a CLI. Libere a memória pelo provedor. |
| [GPT4All](https://docs.gpt4all.io/gpt4all_api_server/home.html) | Procura o aplicativo no menu Iniciar e em pastas conhecidas. Gerencie os modelos diretamente no GPT4All. |
| [GitHub Copilot CLI](https://docs.github.com/en/copilot/concepts/agents/copilot-cli/about-copilot-cli) | Procura `copilot.exe` e `copilot.cmd`. O atalho usa a categoria Terminal. Edite a pasta de trabalho para abrir em um projeto específico. |

## Configurar portas

Em **Configurações**, abra o JSON, edite as portas e clique em **Recarregar**. Perfis antigos adotam os valores do [arquivo de exemplo](../apps.example.json) para os campos ausentes. Atalhos já salvos mantêm seus argumentos e endereços. Use **••• → Editar** para ajustá-los.

| Campo | Padrão |
| --- | --- |
| `lmStudioPort` | 1234 |
| `llamaPort` | 8080 |
| `dockerModelPort` | 12434 |
| `invokePort` | 9090 |
| `openWebUIPort` | 3000 |
| `comfyPort` | 8188 |

Veja também as [integrações com Ollama, ComfyUI, Strata e Basalt](../README.md#recursos-e-descarregamento).
