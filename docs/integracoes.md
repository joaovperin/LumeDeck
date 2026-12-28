# Outros aplicativos para o LumeDeck

O catálogo abaixo é uma pesquisa de compatibilidade. Para criar um atalho agora, use **Adicionar → Apps em execução** ou escolha o arquivo do aplicativo. Para uma interface web, cole a URL local que você já usa. Abrir uma URL exige que o servidor esteja ativo.

## Prioridades para Liberar VRAM

| Prioridade | Candidato | Como integrar | Verificação necessária |
| --- | --- | --- | --- |
| 1 | [LM Studio](https://lmstudio.ai/docs/developer/rest/list) | O launcher já detecta o aplicativo. Listar `loaded_instances` e enviar o `instance_id` escolhido para [POST /api/v1/models/unload](https://lmstudio.ai/docs/developer/rest/unload). | Confirmar a identidade do servidor local e tratar autenticação, porta personalizada e duas instâncias do mesmo modelo. |
| 2 | [llama.cpp em modo router](https://github.com/ggml-org/llama.cpp/blob/master/tools/server/README.md) | Consultar `GET /models` e, nas versões compatíveis, enviar `POST /models/unload?wait=1` com o modelo selecionado. | Restringir a modelos carregados, pois a rota também pausa downloads. Verificar o modo e a versão antes de oferecer a ação. |
| 3 | [Docker Model Runner](https://docs.docker.com/ai/model-runner) | Usar [docker model ps](https://docs.docker.com/reference/cli/docker/model/ps/) para listar e [docker model unload](https://docs.docker.com/reference/cli/docker/model/unload/) para liberar um modelo. | Confirmar que o contexto do Docker é local e que o recurso está ativo. Evitar ações globais e preservar os outros contêineres. |

## Candidatos para o catálogo de atalhos

| Aplicativo | Utilidade | Como cadastrar |
| --- | --- | --- |
| [GitHub Copilot CLI](https://docs.github.com/en/copilot/concepts/agents/copilot-cli/about-copilot-cli) | Agente no terminal | Escolha o executável de `copilot` e use a categoria Terminal. |
| [GPT4All](https://docs.gpt4all.io/gpt4all_api_server/home.html) | Chat e servidor local | Escolha o aplicativo desktop. O servidor local é opcional. |
| [Cherry Studio](https://github.com/CherryHQ/cherry-studio/blob/main/docs/website/content/i18n/english/pre-basic/providers/ollama.md) | Cliente de chat para provedores como Ollama | Cadastre o app desktop. Libere a memória pelo provedor que carrega os pesos. |
| [Open WebUI](https://docs.openwebui.com/getting-started/quick-start/) | Interface web para modelos | Adicione a URL da sua instalação. O exemplo com Docker usa http://localhost:3000. |
| [Stability Matrix](https://github.com/LykosAI/StabilityMatrix/blob/main/docs/package-manager/supported-packages.md) | Gerencia ferramentas de geração de imagens | Cadastre o gerenciador. Se ele iniciar o ComfyUI, confira a porta do servidor no LumeDeck. |
| [Invoke](https://v6.invoke.ai/download/) | Criação e edição de imagens | Selecione o launcher instalado no Windows. |

Ao desenvolver um novo conector, mantenha consultas sob demanda, identifique o serviço antes da autenticação, mostre as instâncias e confirme o resultado. Clientes que compartilham um servidor devem apontar para uma única ação de descarregamento.
