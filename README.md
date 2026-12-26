<p align="center"><img src="docs/capa.png" alt="Por que desligou? Painel com a principal suspeita e o monitor de temperatura"></p>

<p align="center">
<a href="https://github.com/Aluisio205/porquedesligou/releases/latest"><b>Baixar para Windows ou Linux</b></a>
</p>

O computador desliga sozinho e o log do sistema não ajuda? Este programa lê os registros do Windows ou do Linux, encontra cada desligamento inesperado e mostra, em português, o que provavelmente causou e o que testar primeiro.

## O que ele faz

- **Separa queda de desligamento normal.** Diferencia corte súbito, tela azul (ou pânico do kernel), temperatura crítica, botão de energia e falha na suspensão.
- **Aponta suspeitos.** Compara os registros de vídeo, disco, memória, processador e energia, e mostra a força de cada indício.
- **Diz o que testar.** Cada causa vem com uma lista de testes em ordem, que você marca conforme faz.
- **Grava até o último instante.** O monitor salva temperatura e uso a cada 2 segundos. Se o PC cair, você vê os 10 minutos anteriores.
- **Gera um relatório em PDF** no tema claro ou escuro, para guardar ou levar à assistência.

Os dados ficam no seu computador. O programa não envia nada pela internet.

## Telas

As imagens usam dados de exemplo.

| Tema escuro | Tema claro |
| --- | --- |
| ![Visão geral no tema escuro](docs/visao-escuro.png) | ![Visão geral no tema claro](docs/visao-claro.png) |
| **Medições até a queda** | **Monitor ao vivo** |
| ![Gráficos de temperatura e uso antes da queda](docs/queda.png) | ![Monitor de temperatura e uso](docs/monitor.png) |

## Como usar

### Windows 10 e 11 (64 bits)

1. Baixe `PorQueDesligou-Windows.zip` em [Releases](https://github.com/Aluisio205/porquedesligou/releases/latest) e extraia.
2. Abra `PorQueDesligou.exe`. Se aparecer "O Windows protegeu o computador", clique em **Mais informações** e em **Executar assim mesmo**: o programa ainda não tem assinatura digital.
3. Aceite o pedido de administrador para incluir a saúde dos discos e a temperatura.

A temperatura do processador depende do driver [PawnIO](https://pawnio.eu), gratuito e de terceiros. O resto funciona sem ele.

### Linux (x86_64, com systemd)

1. Baixe `PorQueDesligou-x86_64.AppImage` em [Releases](https://github.com/Aluisio205/porquedesligou/releases/latest).
2. Permita a execução e abra:

```bash
chmod +x PorQueDesligou-x86_64.AppImage && ./PorQueDesligou-x86_64.AppImage
```

Se o programa avisar que não consegue ler o log do sistema, siga a instrução que aparece em **Limites desta análise**.

### Opções

| Opção | Efeito |
| --- | --- |
| `--dias 180` | Analisa outro período (o padrão é 90 dias) |
| `--diario PASTA` | Só no Linux: analisa o log copiado de outro computador |

## Limites

- As causas são **indícios, não um laudo**. Quando a energia some, o sistema não consegue registrar o motivo.
- O monitor só ajuda nas quedas que acontecem depois de ligado.
- No Linux, o consumo e a temperatura dependem do que o kernel publica para cada peça.

## Compilar

**Windows**, com o .NET SDK 8 ou mais novo:

```bash
dotnet build windows -c Release -o saida
```

**Linux**, com `curl`, `unzip` e `squashfs-tools`:

```bash
linux/montar-appimage.sh
```

**Testes:**

```bash
node --test linux/testes/testar.js
```

| Pasta | Conteúdo |
| --- | --- |
| `painel/` | Interface e análise, usadas pelos dois sistemas |
| `windows/` | Programa em C#, coletor em PowerShell e monitor |
| `linux/` | Programa em Electron, coletor do `journalctl` e monitor |

## Licença

Distribuído sob a [licença MIT](LICENSE). As bibliotecas embutidas têm licenças próprias, listadas em [TERCEIROS.txt](TERCEIROS.txt).
