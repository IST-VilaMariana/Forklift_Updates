Uma estrutura de launcher que foi criado para o gerenciamento e manutenção dos ativos de simulador de empilhadeira mas que já foi desenvolvido com modularidade o suficiente para adaptar rapidamente a qualquer projeto que terá distribuição e versionamento baseado em releases do Github.

A seguir intruções relevantes para todas etapas de criar ou recompilar um launcher

1- Key

  1° Para efetuar a atualização do software que estiver em um repositorio privado será necessario dentro do github gerar uma chave de acesso para que um usuario  
      Acesse https://github.com/ -> Settings -> Personal access tokens
      
  2° Pegar a chave gerada e salvar em algum local de backup (não será possivel acessar ela novamente, apenas gerando outra)
  3° Colocar o valor da chave em um arquivo "key.txt"
  4° colocar o key.txt na pasta raiz do seu projeto
  

2- Personalização do launcher
  
3- Compilação do projeto
    *substituir o nome do projeto e da sua pasta caso tenha criado do zerado ou altero
    
    dotnet publish LauncherWPF\LauncherWPF.csproj -c Release -r win-x64 --self-contained true /p:PublishSingleFile=true /p:PublishTrimmed=false /p:EnableCompressionInSingleFile=true -o publish

4- Nova Release

  Apartir de um novo repositorio que servirá de controle de versionamento acesse a pagina /releases
