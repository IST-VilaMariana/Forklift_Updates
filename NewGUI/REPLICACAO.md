# 🚀 Launcher Configurável - Guia de Replicação para Outros Projetos

Este launcher foi desenvolvido para ser facilmente replicável para diferentes projetos. Siga este guia para personalizar e usar em seu próprio projeto.

---

## 📋 Pré-requisitos

- .NET 8.0 SDK ou superior
- Repositório GitHub com a estrutura de atualizações
- Visual Studio 2022 ou VS Code

---

## 🔧 Configuração Passo a Passo

### 1. Arquivo de Configuração (`launcher.config.json`)

Este é o coração da personalização. Edite o arquivo `launcher.config.json` na raiz do projeto:

```json
{
  "ApplicationName": "SEU_APLICATIVO",
  "ApplicationSubtitle": "LAUNCHER SYSTEM",
  "CompanyName": "Sua Empresa",
  "CompanyLogoPath": "company_logo.png",
  
  "GitHubRepository": {
    "Owner": "seu-usuario-github",
    "RepoName": "seu-repositorio",
    "Branch": "main"
  },
  
  "Theme": {
    "PrimaryColor": "#cc0000",
    "SecondaryColor": "#ff0000",
    "BackgroundColor": "#1a1a1a",
    "DarkBackgroundColor": "#0d0d0d",
    "TextColor": "#ffffff",
    "LogColor": "#00ff00"
  },
  
  "UI": {
    "WindowTitle": "Seu Launcher",
    "WindowWidth": 800,
    "WindowHeight": 600,
    "ShowLogoLeft": true,
    "LogsExpandedByDefault": false
  }
}
```

### 2. Logo da Empresa

- Crie uma imagem PNG com sua logo (recomendado: 200x200 pixels)
- Salve como `company_logo.png` na raiz do projeto
- O launcher carregará automaticamente esta imagem no canto superior esquerdo

### 3. Estrutura do Repositório GitHub

Seu repositório deve conter um arquivo `version.json` com a seguinte estrutura:

```json
{
  "launcher_version": "1.0.0",
  "launcher_url": "https://github.com/usuario/repo/releases/download/v1.0.0/launcher.zip",
  "launcher_sha256": "hash_sha256_do_arquivo",
  "simulator_version": "2.0.0",
  "simulator_url": "https://github.com/usuario/repo/releases/download/v2.0.0/app.zip",
  "simulator_sha256": "hash_sha256_do_arquivo"
}
```

---

## 🎨 Personalização de Cores

No `launcher.config.json`, você pode personalizar todas as cores:

- **PrimaryColor**: Cor principal (botões, bordas)
- **SecondaryColor**: Cor secundária (hover effects)
- **BackgroundColor**: Fundo da janela
- **DarkBackgroundColor**: Fundo dos painéis escuros
- **TextColor**: Cor do texto
- **LogColor**: Cor do texto do console de logs

Use cores no formato hexadecimal: `#RRGGBB`

---

## 🏗️ Compilação

### Debug
```bash
dotnet build ForkliftLauncherWPF\ForkliftLauncherWPF.csproj
```

### Release (Single File)
```bash
dotnet publish ForkliftLauncherWPF\ForkliftLauncherWPF.csproj -c Release -r win-x64 --self-contained true /p:PublishSingleFile=true /p:PublishTrimmed=false /p:EnableCompressionInSingleFile=true -o publish
```

Os arquivos compilados estarão na pasta `publish/`

---

## 📁 Arquivos Necessários na Distribuição

Ao distribuir seu launcher, certifique-se de incluir:

1. `Launcher.exe` (ou nome do seu executável)
2. `launcher.config.json` (configuração)
3. `company_logo.png` (logo da empresa)
4. `local.json` (será criado automaticamente na primeira execução)

---

## ✨ Novos Recursos

### Console de Logs Retrátil
- Clique na seta (▼/▲) para expandir/colapsar o console de logs
- Útil para interfaces mais limpas quando os logs não são necessários
- Configurável via `LogsExpandedByDefault` no arquivo de configuração

### Barra de Progresso Moderna
- Cantos arredondados para um visual mais moderno
- Animação suave de preenchimento

### Logo Personalizável
- Adicione a identidade visual da sua empresa
- Posicionamento automático no canto superior esquerdo

---

## 🔄 Fluxo de Atualização

1. Launcher verifica `version.json` no GitHub
2. Compara versões locais com remotas
3. Baixa atualizações se necessário
4. Verifica integridade (SHA256)
5. Extrai e instala
6. Inicia a aplicação

---

## 🐛 Resolução de Problemas

### Logo não aparece
- Verifique se o arquivo `company_logo.png` está na mesma pasta que o executável
- Certifique-se de que o caminho em `CompanyLogoPath` está correto

### Erro ao conectar ao GitHub
- Verifique as configurações em `GitHubRepository`
- Certifique-se de que o repositório é público ou que tem as credenciais corretas
- Verifique a conectividade com a internet

### Console de logs não expande
- Verifique se há erros no arquivo de configuração
- Tente redefinir `LogsExpandedByDefault` para `true` ou `false`

---

## 📞 Suporte

Para suporte adicional ou dúvidas sobre a implementação, consulte a documentação do código ou entre em contato com a equipe de desenvolvimento.

---

## 📝 Checklist de Replicação

- [ ] Editar `launcher.config.json` com informações do projeto
- [ ] Criar repositório GitHub com estrutura correta
- [ ] Adicionar `version.json` no repositório
- [ ] Criar logo da empresa (`company_logo.png`)
- [ ] Testar localmente antes de distribuir
- [ ] Compilar versão Release
- [ ] Distribuir arquivos necessários

---

**Desenvolvido com ❤️ para facilitar a distribuição de aplicações**
