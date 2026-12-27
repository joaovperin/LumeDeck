# LumeDeck

Launcher para ferramentas de IA no Windows. A biblioteca abre apps, CLIs e endereços web. O monitor exibe CPU, memória e VRAM. A bandeja dá acesso aos mesmos atalhos com a janela fechada.

## Executar

Windows 10 ou 11 x64 com .NET Framework 4.8. O executável é portátil. A compilação usa o C# do Windows e WPF, sem pacotes externos ou privilégios administrativos.

```powershell
.\build.ps1
.\bin\LumeDeck.exe
```

Para iniciar na bandeja, use `LumeDeck.exe --tray`. Abrir o executável outra vez restaura a janela existente. Fechar ou minimizar oculta a interface. Use **Sair** no ícone da bandeja para terminar o processo. O programa não instala um serviço nem se cadastra na inicialização do Windows.

## Biblioteca

- Na primeira execução, a detecção local procura programas conhecidos em Aplicativos do Windows, menu Iniciar, pastas de instalação e PATH. Ela cria a lista de atalhos sem executar os destinos.
- Use **Detectar apps** para revisar descobertas posteriores. **Adicionar** aceita executáveis, atalhos, arquivos CMD/BAT e links HTTP(S). Use **•••** para mover, editar ou remover um atalho. A remoção pede confirmação e preserva o aplicativo instalado.
- Para uma ferramenta de terminal, escolha o executável ou script, use a categoria Terminal e informe uma pasta de trabalho. Se não informar a pasta, o launcher usa o diretório pessoal. Uma CLI que encerra logo após a execução pode fechar a janela do console.
- Execute apenas atalhos e argumentos confiáveis. Clicar em um app o abre imediatamente. O launcher não solicita elevação.

## Configuração

A engrenagem permite abrir `%LOCALAPPDATA%\LumeDeck\apps.json` no Bloco de Notas e recarregar as alterações. Veja [o exemplo sem dados pessoais](apps.example.json). A ordem do array é a ordem na tela. Cada item usa `name` e `target`, com `group`, `folder` e `arguments` opcionais. Variáveis como `%LOCALAPPDATA%` são aceitas no caminho. Apps empacotados usam `store:FamiliaDoPacote!App`.

O programa grava mudanças da interface por substituição atômica e mantém a versão anterior em `apps.json.bak`. JSON inválido bloqueia novas gravações até a correção e recarga. Evite incluir credenciais em argumentos. Não envie o JSON pessoal ou capturas reais em issues públicas.

## Recursos e descarregamento

A janela visível lê CPU e RAM pelas APIs do Windows a cada dois segundos. A primeira GPU NVIDIA usa NVML do sistema. Onde ela não estiver disponível, o app tenta exibir os bytes de memória dedicada em uso no adaptador mais ocupado pelo contador do Windows. Nesse caso, o percentual pode ficar indisponível. Os gráficos usam amostras locais e a coleta é suspensa na bandeja. O processo continua residente em memória.

**Liberar VRAM** faz consultas locais sob demanda. Marque os itens, clique em **Revisar** e confirme **Descarregar**. O app não encerra processos, não apaga arquivos e não altera drivers.

| Serviço | Endereço local | Ação |
| --- | --- | --- |
| Ollama | Porta 11434 | Lista os [modelos carregados](https://docs.ollama.com/api/ps) e solicita saída com `keep_alive: 0` |
| Strata Desktop | Porta automática | Localiza o host do desktop e usa a API interna de instâncias. Uma atualização pode mudar essa API |
| ComfyUI | Porta 8188 | Verifica a fila antes da confirmação e de novo antes de solicitar [liberação do cache](https://github.com/Comfy-Org/ComfyUI/blob/master/server.py) |

Para alterar portas, edite `ollamaPort`, `comfyPort` ou `strataPort`. Zero ativa a descoberta do Strata. As consultas de modelos são limitadas a 127.0.0.1, sem proxy, autenticação ou redirecionamentos. O ComfyUI oferece o cache inteiro e não informa quais pesos estão residentes nessa consulta. Uma fila pode mudar entre verificação e envio. Em outros motores uma geração pode ser interrompida. O próprio sistema e outros apps também ocupam VRAM. O resultado não garante uma quantidade de memória livre.

## Desenvolvimento

```powershell
.\build.ps1 -Test
```

Os testes verificam configuração, ordenação, detecção, leitura de sensores e renderização. As consultas aos motores reais são somente de leitura. Descarregamentos usam um transporte simulado. As imagens de diagnóstico ficam em `bin` e podem mostrar apps e hardware locais. A integração contínua empacota apenas o executável de produção.

O código está em `src`. O ícone pode ser regenerado com `assets\GenerateIcon.ps1`. Para distribuir uma versão, use somente o executável compilado. O repositório não inclui configurações reais ou telemetria.
