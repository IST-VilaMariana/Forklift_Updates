# Instruções para a Logo da Empresa

## 📐 Especificações Recomendadas

- **Formato**: PNG (com transparência)
- **Dimensões**: 200x200 pixels (mínimo 100x100, máximo 300x300)
- **Tamanho do arquivo**: Máximo 500KB
- **Fundo**: Transparente (recomendado)
- **Nome do arquivo**: `company_logo.png`

## 📍 Localização

Coloque o arquivo `company_logo.png` na **raiz do projeto**, ao lado de:
- `launcher.config.json`
- `NewGUI.sln`

## 🎨 Dicas de Design

### Para melhor visualização:
1. Use cores que contrastem com o fundo escuro (#1a1a1a)
2. Evite logos muito detalhadas (podem ficar pequenas)
3. Prefira logos vetoriais convertidas para PNG
4. Teste com fundo escuro antes de finalizar

### Exemplo de estrutura:
```
NewGUI/
├── launcher.config.json
├── company_logo.png          ← Coloque sua logo aqui!
├── NewGUI.sln
└── ForkliftLauncherWPF/
    └── ...
```

## 🖼️ Como Criar Sua Logo

### Opção 1: Usar um editor de imagens
- Photoshop, GIMP, Paint.NET
- Crie em 200x200px
- Salve como PNG com transparência

### Opção 2: Converter logo existente
Se você já tem uma logo em outro formato:

1. Abra em um editor de imagens
2. Redimensione para 200x200 pixels
3. Remova o fundo (deixe transparente)
4. Exporte como PNG

### Opção 3: Usar um gerador online
Ferramentas gratuitas:
- Canva (canva.com)
- Figma (figma.com)
- LogoMakr (logomakr.com)

## 🔄 Atualização da Logo

Para alterar a logo depois:
1. Substitua o arquivo `company_logo.png`
2. Recompile o projeto
3. Distribua a nova versão

## ⚙️ Configuração Adicional

No arquivo `launcher.config.json`, você pode configurar:

```json
{
  "CompanyLogoPath": "company_logo.png",
  "UI": {
    "ShowLogoLeft": true
  }
}
```

- `CompanyLogoPath`: Nome do arquivo da logo
- `ShowLogoLeft`: true = exibe logo, false = oculta

## ❓ Problemas Comuns

### Logo não aparece?
- ✓ Verifique se o arquivo está na raiz do projeto
- ✓ Certifique-se de que o nome é exatamente `company_logo.png`
- ✓ Confirme que o arquivo foi copiado para a pasta de publicação
- ✓ Verifique se o formato é PNG

### Logo está muito grande/pequena?
- Edite o XAML em `MainWindow.xaml`
- Procure por `CompanyLogo`
- Ajuste `Height` e `Width`

### Logo com fundo branco?
- Reexporte com transparência
- Ou ajuste as cores do tema para combinar

---

## 📝 Exemplo Placeholder

Se você não tem uma logo ainda, pode usar um placeholder temporário.
Crie um arquivo PNG simples com:
- Fundo transparente
- Texto com o nome da empresa
- Cores que contrastem com fundo escuro

---

**Dica**: Mantenha um backup da logo original em alta resolução para futuras modificações!
