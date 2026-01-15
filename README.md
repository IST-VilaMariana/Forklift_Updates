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

4- Nova Release (essa etapa também deve ser executada para subir novas versões do software final, uma mesma release pode receber atualização tanto do software quanto do launcher, desde que todas informações no arquivo version.json estejam devidamente atualizados de forma correspondente)

  Altere o nome do launcher compilado no passo anterior para Launcher-x.x.x.exe (atenção em colocar o mesmo versionamento que será utilizado no releases)
  Compacte no formato .Zip
  Altere o nome da pasta compactada para Launcher-x.x.x.zip 
  
  Apartir de um novo repositorio que servirá de controle de versionamento acesse a pagina /releases

  Clique no botão Draft new release

  Coloque a Tag e o release title como vX.X.X de forma compativel com o versionamento anterior

  Se for uma alteração já validada certifique que a opção "Set as the latest release" esteja marcada pois o launcher sempre ira puxar a versão mais atual

  Upload seu arquivo .zip no local indicado e espere o carregamento finalizar

  Publique a release, certifique da publicação voltando na pagina /releases e verificando todas informações, o arquivo publico irá aparecer com um código de identificação SHA256, copie apenas o código

  Abra o arquivo version.json que está nesse repositorio, dentro do arquivo deve alterar as informações referente a atualização efetuada, atualização da versão é apenas o versionamento, a tag deve possuir o v inicial, o asset deve ser o nome do seu arquivo .zip e o sha256 é a identificação que o proprio git te entrega ao verificar as releases, mas também pode ser pego diretamente no seu pc utilizando o Power Shell   
