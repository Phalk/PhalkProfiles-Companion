using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace PhalkProfilesStandalone
{
    static class Localization
    {
        static readonly Dictionary<string, string> English = new Dictionary<string, string>(StringComparer.Ordinal);
        static readonly Dictionary<string, string> PortugueseErrors = new Dictionary<string, string>(StringComparer.Ordinal);
        static readonly Dictionary<string, string> PortuguesePrefixes = new Dictionary<string, string> { { "Invalid metadata: ", "Metadados inválidos: " }, { "Invalid hash: ", "Hash inválido: " }, { "Duplicate or invalid destination: ", "Destino duplicado ou inválido: " }, { "File is still being written: ", "O arquivo ainda está sendo gravado: " }, { "Invalid relative path: ", "Caminho relativo inválido: " }, { "Mapping required: ", "Mapeamento necessário: " }, { "Link/reparse point not allowed: ", "Link ou ponto de redirecionamento não permitido: " }, { "Partial coverage: ", "Cobertura parcial: " } };
        static readonly Dictionary<string, string> EnglishPrefixes = new Dictionary<string, string> {
            { "Revisão pendente: ", "Review pending: " }, { "Detecção de saves desativada para ", "Save detection disabled for " },
            { "Saves já configurados para ", "Saves already configured for " }, { "Monitorando possíveis saves de ", "Monitoring possible saves for " },
            { "Analisando arquivos alterados de ", "Analyzing changed files for " }, { "Não foi possível iniciar a detecção: ", "Could not start detection: " },
            { "Erro na detecção: ", "Detection error: " }, { "Falha na sincronização: ", "Sync failed: " }, { "Falha ao ler os jogos: ", "Could not read games: " },
            { "Saves e backups — ", "Save backups — " }, { "Revisar saves detectados — ", "Review detected saves — " },
            { "Selecione um local válido para cada save.\n\n", "Select a valid location for every save.\n\n" },
            { "A restauração foi concluída, mas os novos locais não puderam ser salvos para futuros backups: ", "Restore completed, but the new locations could not be saved for future backups: " },
            { "Restauração concluída. As cópias de segurança ficam em ", "Restore complete. Safety copies are stored in " },
            { "Não foi possível concluir a detecção: ", "Could not complete detection: " }, { "Backups pendentes: ", "Pending backups: " }
        };
        static volatile string preference = "system";
        static string filePath;
        static CultureInfo systemCulture;
        public static string Preference { get { return preference; } }
        public static bool IsPortuguese { get { return preference == "pt-BR" || (preference == "system" && SystemCulture.TwoLetterISOLanguageName.Equals("pt", StringComparison.OrdinalIgnoreCase)); } }
        static CultureInfo SystemCulture { get { return systemCulture ?? CultureInfo.CurrentUICulture; } }
        static Localization()
        {
            Add("No Windows, desative a ativação automática do Não Perturbe durante jogos e tela cheia.", "In Windows, turn off automatic Do Not Disturb during games and full-screen apps.");
            Add("Caso contrário, as notificações de conquistas podem não aparecer.", "Otherwise, achievement notifications may not appear.");
            Add("Ver conquistas locais", "View local achievements"); Add("Veja as conquistas encontradas nos arquivos locais dos jogos.", "View achievements found in local game files.");
            Add("Todas", "All"); Add("Desbloqueadas", "Unlocked"); Add("Bloqueadas", "Locked"); Add("Não informado", "Unknown");
            Add("Conquista", "Achievement"); Add("Estado", "Status"); Add("Desbloqueada em", "Unlocked on"); Add("Descrição", "Description");
            Add("Desbloqueada", "Unlocked"); Add("Bloqueada", "Locked"); Add("(sem definição)", "(no definition)");
            Add("Lendo conquistas locais...", "Reading local achievements..."); Add("Mais de um arquivo encontrado; confirme a associação em Conquistas.", "Multiple files found; confirm the match in Achievements.");
            Add("Nenhum arquivo de progresso encontrado", "No progress file found"); Add("Não encontradas", "Not found");
            Add("Nenhum jogo com conquistas locais detectado. Aguarde a detecção ou revise as associações em Conquistas.", "No games with local achievements detected. Wait for detection or review matches in Achievements.");
            Add("Abrir notificações do Windows", "Open Windows notification settings"); Add("Notificações do Windows", "Windows notifications");
            Add("Ajuste o Não Perturbe e as notificações durante jogos nas configurações do Windows.", "Adjust Do Not Disturb and gaming notifications in Windows settings.");
            Add("Conquistas locais", "Local achievements"); Add("Há associações que precisam de confirmação em Conquistas.", "Some matches need confirmation in Achievements.");
            Add("Detectar e revisar associações...", "Detect and review matches..."); Add("Revisar associações de conquistas", "Review achievement matches"); Add("Confirmar associação", "Confirm match");
            Add("Jogos compatíveis são identificados automaticamente; associações duvidosas pedem confirmação.", "Compatible games are identified automatically; uncertain matches require confirmation.");
            Add("Há mais de uma associação possível. Selecione um jogo e confira os arquivos antes de confirmar.", "There is more than one possible match. Select a game and check the files before confirming.");
            Add("Algumas associações precisam de confirmação. Selecione um jogo e confira os arquivos antes de confirmar.", "Some matches require confirmation. Select a game and check the files before confirming.");
            Add("A detecção já está em andamento. Tente novamente em instantes.", "Detection is already running. Please try again shortly."); Add("Este jogo já possui uma configuração de conquistas.", "This game already has an achievement configuration.");
            Add("A sincronização está em andamento. A detecção será aplicada automaticamente em instantes.", "Synchronization is in progress. Detection will be applied automatically shortly.");
            Add("Arquivo ainda não encontrado", "File not found yet");
            Add("Arquivo de definições (nome e descrição das conquistas)", "Definitions file (achievement names and descriptions)");
            Add("Selecione achievements.json em steam_settings ou o tenoke.ini do jogo.", "Select achievements.json in steam_settings or the game's tenoke.ini.");
            Add("Exibir notificações de conquistas locais", "Show local achievement notifications");
            Add("Testar notificação de conquista", "Test achievement notification");
            Add("Esta é uma conquista de teste", "This is a test achievement");
            Add("O overlay aparece sobre jogos em janela sem bordas (windowed fullscreen); não funciona em tela cheia exclusiva.", "The overlay appears over borderless windowed games (windowed fullscreen); it does not work in exclusive fullscreen.");
            Add("Notificar novas conquistas locais no Windows", "Show Windows notifications for new local achievements");
            Add("Conquista desbloqueada!", "Achievement unlocked!");
            Add("Tamanho dos saves: nenhum arquivo selecionado", "Save size: no files selected"); Add("Calculando tamanho dos saves...", "Calculating save size..."); Add("Não foi possível calcular o tamanho dos saves.", "Could not calculate save size.");
            Add("Remover backup deste jogo...", "Remove this game's backup..."); Add("Remover backup", "Remove backup"); Add("Este jogo não possui um backup configurado.", "This game has no configured backup.");
            Add("Backups", "Backups"); Add("Adicionar novo backup", "Add new backup"); Add("Configurar backup", "Configure backup"); Add("Não detectado", "Not detected");
            Add("Escolha um jogo detectado para configurar seus saves.", "Choose a detected game to configure its saves.");
            Add("Selecione um backup configurado ou clique em Adicionar novo backup.", "Select a configured backup or click Add new backup.");
            Add("Detectar Save Automaticamente", "Detect saves automatically"); Add("Monitorar alterações...", "Monitor changes..."); Add("Locais conhecidos", "Known locations");
            Add("Confirmar jogo", "Confirm game"); Add("Sim, é este jogo", "Yes, this is the game");
            Add("Não encontramos um jogo exato ou semelhante no catálogo. Você pode monitorar alterações ou adicionar os caminhos manualmente.", "No exact or similar game was found in the catalog. You can monitor changes or add paths manually.");
            Add("Nenhum local conhecido existente foi encontrado para este jogo. Você pode detectar alterações ou adicionar caminhos manualmente.", "No existing known locations were found for this game. You can monitor changes or add paths manually.");
            Add("Marque apenas os saves deste jogo. O catálogo pode estar desatualizado; sugestões da comunidade não são verificadas. ", "Select only this game's saves. The catalog may be outdated; community suggestions are unverified. ");
            Add("Armazenamento Phalk Cloud", "Phalk Cloud storage"); Add("Atualizar", "Refresh");
            Add("Carregando armazenamento...", "Loading storage..."); Add("Consultando armazenamento...", "Checking storage...");
            Add("Configure sua conta para consultar o armazenamento.", "Configure your account to check storage."); Add("Não foi possível consultar o armazenamento. Clique em Atualizar.", "Could not check storage. Click Refresh.");
            Add("DESTINO DO BACKUP", "BACKUP DESTINATION"); Add("Escolha onde suas cópias serão guardadas. O destino vale para todos os jogos.", "Choose where your backups are stored. This destination applies to all games.");
            Add("O destino vale para todos os jogos.", "This destination applies to all games."); Add("Configure o destino e escolha um jogo para gerenciar seus saves.", "Set the destination and choose a game to manage its saves.");
            Add("Escolher destino...", "Choose destination..."); Add("Configure Backup", "Configure Backup"); Add("ARQUIVOS DE SAVE", "SAVE FILES"); Add("Selecione o que deve ser incluído no backup deste jogo.", "Choose what to include in this game's backup.");
            Add("AUTOMAÇÃO", "AUTOMATION"); Add("Configure o comportamento para este jogo.", "Configure behavior for this game.");
            Add("BACKUP E RESTAURAÇÃO", "BACKUP AND RESTORE"); Add("Salve a configuração e crie uma cópia. Para restaurar, feche o jogo primeiro.", "Save the settings and create a backup. Close the game before restoring."); Add("Salvar configuração", "Save settings");
            Add("Nenhum backup disponível neste destino.", "No backups are available in this destination."); Add("Escolha o backup de outro computador para vincular este jogo. Nenhum arquivo será restaurado ainda.", "Choose a backup from another computer to link this game. No files will be restored yet."); Add("Escolha uma cópia para revisar os arquivos e os locais de restauração.", "Choose a backup to review its files and restore locations.");
            Add("Nenhum save selecionado. Use Detectar saves ou adicione um arquivo ou pasta.", "No saves selected. Use Detect saves or add a file or folder.");
            Add("Nenhum save selecionado. Use a detecção automática ou adicione um arquivo ou pasta.", "No saves selected. Use automatic detection or add a file or folder.");
            Add("Usa a conta configurada no aplicativo.\n\nO servidor mantém somente o backup mais recente de cada jogo.", "Uses the account configured in the app.\n\nThe server keeps only the latest backup for each game.");
            Add("Visão geral", "Overview"); Add("Jogos detectados", "Detected games"); Add("Saves e backups", "Save backups"); Add("Sincronização", "Synchronization"); Add("Configurações", "Settings");
            Add("Enviar conquistas do GOG Galaxy", "Send GOG Galaxy achievements"); Add("Usa o banco local do GOG Galaxy e jogos GOG detectados neste PC.", "Uses the local GOG Galaxy database and GOG games detected on this PC.");
            Add("Enviar conquistas locais de emuladores", "Send local emulator achievements"); Add("Configurar jogos e arquivos locais...", "Configure games and local files...");
            Add("Conquistas", "Achievements"); Add("Configure o envio de conquistas para o Phalk Profiles.", "Configure achievement syncing to Phalk Profiles."); Add("Enviar conquistas da Steam junto com o tempo de jogo", "Send Steam achievements with playtime"); Add("Usa os dados locais da conta Steam ativa, sem chave da Steam Web API.", "Uses local data from the active Steam account; no Steam Web API key is required."); Add("Algumas conquistas podem não estar disponíveis no cache da Steam.", "Some achievements may not be available in the Steam cache."); Add("Aguarde a sincronização terminar antes de alterar as conquistas.", "Wait for synchronization to finish before changing achievement settings.");
            Add("Executando em segundo plano", "Running in the background"); Add("Sua atividade, seus jogos e seus backups em um só lugar.", "Your activity, games and backups in one place.");
            Add("SESSÃO ATUAL", "CURRENT SESSION"); Add("Acesso rápido", "Quick access"); Add("Configure seus saves, revise detecções ou atualize seu perfil.", "Configure saves, review detected files or update your profile.");
            Add("Gerenciar saves", "Manage saves"); Add("Ver jogos", "View games"); Add("Revisar saves detectados", "Review detected saves"); Add("Testar notificação", "Test notification");
            Add("Jogos instalados, atalhos da Steam e jogos adicionados manualmente.", "Installed games, Steam shortcuts and manually added games."); Add("Atualizar lista", "Refresh list"); Add("Adicionar jogo...", "Add game...");
            Add("Jogo", "Game"); Add("Origem", "Source"); Add("Localização", "Location"); Add("Pesquisar", "Search"); Add("Adicionar jogo", "Add game"); Add("Nome do jogo", "Game name"); Add("Adicionar", "Add"); Add("Atalho Steam", "Steam shortcut");
            Add("Escolha um jogo para configurar arquivos, destinos e restaurações.", "Choose a game to configure files, destinations and restores."); Add("Atualizar jogos", "Refresh games"); Add("Revisar detecções", "Review detections");
            Add("Selecione um jogo acima para ver e configurar seus saves.", "Select a game above to view and configure its saves."); Add("O jogo não está mais na lista de jogos detectados. Atualize a lista ou adicione-o manualmente.", "The game is no longer in the detected games list. Refresh the list or add it manually.");
            Add("Envie seus jogos e acompanhe a atividade no Phalk Profiles.", "Send your games and track activity on Phalk Profiles."); Add("Sincronizar perfil", "Sync profile"); Add("Envia jogos e tempos detectados para a conta configurada.", "Send detected games and playtime to the configured account.");
            Add("Sincronizar agora", "Sync now"); Add("Abrir meu perfil", "Open my profile"); Add("Restaurar tempo na Steam", "Restore Steam playtime"); Add("Aplica aos atalhos Steam os tempos maiores encontrados no perfil. Feche a Steam antes de continuar.", "Apply higher profile playtime to Steam shortcuts. Close Steam first."); Add("Aplicar tempo aos atalhos", "Apply playtime to shortcuts");
            Add("Gerencie sua conta e o início automático do aplicativo.", "Manage your account and application startup."); Add("Conta Phalk Profiles", "Phalk Profiles account"); Add("A senha é protegida pela conta do Windows.", "Your password is protected by your Windows account.");
            Add("Usuário", "Username"); Add("Senha", "Password"); Add("Iniciar junto com o Windows", "Start with Windows"); Add("Iniciar minimizado na bandeja", "Start minimized to tray"); Add("Salvar configurações", "Save settings"); Add("Testar conexão", "Test connection"); Add("Configurações salvas.", "Settings saved."); Add("Conexão e autenticação confirmadas.", "Connection and authentication successful.");
            Add("Idioma", "Language"); Add("Idioma do sistema / System language", "System language / Idioma do sistema"); Add("Aplicar idioma", "Apply language"); Add("Idioma aplicado.", "Language applied.");
            Add("1. Escolher destino...", "1. Choose destination..."); Add("Reenviar backups pendentes", "Retry pending backups"); Add("2. Arquivos e pastas de save deste jogo", "2. Save files and folders for this game");
            Add("Detectar saves...", "Detect saves..."); Add("Adicionar arquivo...", "Add file..."); Add("Adicionar pasta...", "Add folder..."); Add("Remover selecionado", "Remove selected");
            Add("Fazer backup automaticamente ao fechar o jogo", "Back up automatically when the game closes"); Add("Não sugerir detecção automática para este jogo", "Do not suggest automatic detection for this game");
            Add("3. Salvar configuração", "3. Save configuration"); Add("Fazer backup agora", "Back up now"); Add("Histórico e restauração...", "History and restore..."); Add("Vincular histórico de outro PC...", "Link history from another PC...");
            Add("Download Save", "Download Save"); Add("Change Restore Folder", "Change Restore Folder"); Add("Continue", "Continue"); Add("Remove this game's backup...", "Remove this game's backup...");
            Add("Configuração salva.", "Configuration saved."); Add("Há alterações nos caminhos ou nas opções deste jogo que ainda não foram salvas. Descartar as alterações?", "There are unsaved changes to this game's paths or options. Discard them?");
            Add("Detectar saves", "Detect saves"); Add("Os drives disponíveis estão sendo monitorados. Abra o jogo, salve seu progresso e clique em Finalizar detecção.", "Available drives are being monitored. Open the game, save your progress and click Finish detection."); Add("Finalizar detecção", "Finish detection");
            Add("Nenhum arquivo com aparência de save foi alterado durante a detecção. Você pode adicioná-lo manualmente. ", "No likely save files changed during detection. You can add them manually. "); Add("Marque os arquivos de save deste jogo. A detecção pode incluir arquivos de outros jogos. ", "Select this game's save files. Detection may include files from other games. "); Add("Alguns locais não puderam ser monitorados: ", "Some locations could not be monitored: "); Add("Adicionar selecionados", "Add selected");
            Add("Destino dos backups", "Backup destination"); Add("Pasta local", "Local folder"); Add("Pasta de destino", "Destination folder"); Add("Procurar...", "Browse..."); Add("Servidor", "Host"); Add("Porta", "Port"); Add("Pasta", "Folder"); Add("Arquivo", "File"); Add("Usar FTPS explícito", "Use explicit FTPS"); Add("Modo passivo", "Passive mode"); Add("Detectar saves automaticamente", "Detect saves automatically"); Add("Versões por jogo:", "Versions per game:"); Add("Ilimitado", "Unlimited"); Add("Testar e usar", "Test and use"); Add("Porta inválida.", "Invalid port.");
            Add("FTP sem TLS não criptografa a senha nem os arquivos. Continuar?", "Plain FTP does not encrypt credentials or files. Continue?"); Add("Os backups pendentes serão enviados para este destino. Continuar?", "Pending backups will be sent to this destination. Continue?");
            Add("Vincular histórico existente", "Link existing history"); Add("Histórico e restauração", "History and restore"); Add("Vincular histórico selecionado", "Link selected history"); Add("Revisar versão selecionada", "Review selected version");
            Add("Feche o jogo antes de restaurar os saves.", "Close the game before restoring saves."); Add("O jogo está em execução. Feche-o antes de restaurar os saves.", "The game is running. Close it before restoring saves.");
            Add("Escolher locais de restauração", "Choose restore locations"); Add("Confira onde cada save será restaurado. Para mudar um local, selecione a linha e clique em Alterar local. Os caminhos relativos do backup são preservados dentro das pastas escolhidas.", "Review where each save will be restored. Select a row and click Change location to change it. Backup-relative paths are preserved inside selected folders.");
            Add("Save no backup", "Save in backup"); Add("Novo local neste PC", "New location on this PC"); Add("Tipo", "Type"); Add("Alterar local...", "Change location..."); Add("Usar local padrão", "Use default location"); Add("Revisar arquivos", "Review files"); Add("Cancelar", "Cancel"); Add("Selecione um save na lista.", "Select a save in the list."); Add("<selecione um local>", "<select a location>");
            Add("Restaurar", "Restore"); Add("Restaurar em uma nova pasta", "Restore to a new folder"); Add("Selecione a pasta onde os saves serão restaurados.", "Select the folder where saves will be restored.");
            Add("Confirmar restauração", "Confirm restore"); Add("Confira os arquivos abaixo e feche o jogo antes de continuar. Os arquivos atuais serão copiados para uma pasta de segurança antes da restauração.", "Review the files below and close the game first. Existing files will be copied to a safety folder before restoration."); Add("Restaurar arquivos", "Restore files");
            Add("Escolha os arquivos de save", "Choose save files"); Add("Escolha a pasta dos saves", "Choose the save folder"); Add("Escolha o executável do jogo", "Choose the game executable"); Add("Executáveis (*.exe)|*.exe", "Executables (*.exe)|*.exe"); Add("Selecione a pasta onde os arquivos deste save serão restaurados.", "Select the folder where this save's files will be restored."); Add("Escolha o novo local e nome do arquivo de save", "Choose the save file's new location and name");
            Add("Abrir PhalkProfiles-Companion", "Open PhalkProfiles-Companion"); Add("Aplicar tempo do perfil à Steam", "Apply profile playtime to Steam"); Add("Abrir site do Phalk Profiles", "Open Phalk Profiles website"); Add("Sair", "Exit"); Add("Jogo: nenhum detectado", "Game: none detected"); Add("Nenhum jogo detectado", "No game detected"); Add("Pronto para sincronizar.", "Ready to sync."); Add("Aguardando um jogo ser detectado.", "Waiting for a game to be detected.");
            Add("Teste de notificação: o aplicativo está em execução.", "Notification test: the application is running."); Add("Fazer backup dos saves?", "Back up saves?"); Add("Backup dos saves", "Save backup"); Add("Não há saves aguardando revisão.", "There are no saves awaiting review."); Add("Caminhos salvos. Criar o primeiro backup agora?", "Paths saved. Create the first backup now?");
            Add("Nenhum arquivo foi identificado automaticamente; você poderá escolher os caminhos manualmente.", "No files were detected automatically; you can choose paths manually."); Add("\n\nSim: configurar os saves.\nNão: não perguntar novamente para este jogo.\nCancelar: decidir depois.", "\n\nYes: configure saves.\nNo: do not ask again for this game.\nCancel: decide later.");
            Add("Detecção automática de saves desativada.", "Automatic save detection is disabled."); Add("Configure seu usuário e senha antes de sincronizar.", "Configure your username and password before syncing."); Add("Nenhum jogo encontrado para sincronizar.", "No games found to sync."); Add("Erro de sincronização", "Sync error"); Add("Erro ao ler jogos", "Error reading games");
            Add("Informe o usuário e a senha.", "Enter your username and password."); Add("Aguarde a sincronização terminar antes de alterar a conta.", "Wait for synchronization to finish before changing accounts.");
            Add("Escolha um caminho absoluto para o save.", "Choose an absolute path for the save."); Add("O destino escolhido deve ser uma pasta.", "The selected destination must be a folder."); Add("O destino escolhido deve ser um arquivo.", "The selected destination must be a file."); Add("Caminho de arquivo inválido no backup.", "Invalid file path in the backup.");
            Add("Selecione um local válido para cada save.\n\n", "Select a valid location for every save.\n\n"); Add("A restauração foi concluída, mas os novos locais não puderam ser salvos para futuros backups: ", "Restore completed, but the new locations could not be saved for future backups: "); Add("Restauração concluída. As cópias de segurança ficam em ", "Restore complete. Safety copies are stored in ");
            Add("Não foi possível concluir a detecção: ", "Could not complete detection: "); Add("Não foi possível iniciar a detecção: ", "Could not start detection: "); Add("Erro na detecção: ", "Detection error: "); Add("Falha na sincronização: ", "Sync failed: "); Add("Falha ao ler os jogos: ", "Could not read games: "); Add("Revisão pendente: ", "Review pending: ");
            Error("Configure save paths first.", "Configure os caminhos dos saves primeiro."); Error("Select a destination folder.", "Selecione uma pasta de destino."); Error("The destination must be outside the pending queue.", "O destino deve ficar fora da fila de backups pendentes."); Error("The manual games list is invalid.", "A lista de jogos manuais é inválida."); Error("Enter a game name.", "Informe o nome do jogo."); Error("Select an existing executable.", "Selecione um executável existente."); Error("This executable is already in the manual games list.", "Este executável já está na lista de jogos manuais."); Error("Backup metadata does not match the archive.", "Os metadados do backup não correspondem ao arquivo."); Error("Manifest mismatch.", "O manifesto do backup não corresponde ao esperado."); Error("No files found; empty backup rejected.", "Nenhum arquivo encontrado; o backup vazio foi recusado."); Error("Archive contains unexpected or missing entries.", "O arquivo de backup contém entradas inesperadas ou ausentes."); Error("Invalid identifier.", "Identificador inválido."); Error("Invalid file path.", "Caminho de arquivo inválido."); Error("Invalid size.", "Tamanho inválido."); Error("Select an absolute folder path.", "Selecione um caminho de pasta absoluto."); Error("Invalid FTP folder.", "Pasta FTP inválida."); Error("Enter an FTP host (without protocol), a valid port, and a username.", "Informe o servidor FTP sem protocolo, uma porta válida e o usuário."); Error("The save folder includes the backup queue. Select a more specific folder.", "A pasta de saves inclui a fila de backups. Selecione uma pasta mais específica."); Error("The local backup folder cannot contain or be inside the save paths.", "A pasta de backup não pode conter os saves nem estar dentro deles."); Error("Uploaded backup could not be confirmed; keeping the local copy.", "Não foi possível confirmar o backup enviado; a cópia local foi mantida.");
            Error("Pending upload — configure a backup destination.", "Backup pendente — configure um destino de backup."); Error("Invalid save settings.", "As configurações de saves são inválidas."); Error("Invalid save location mappings.", "Os mapeamentos de locais de saves são inválidos."); Error("Invalid backup identifier.", "Identificador de backup inválido."); Error("Backup metadata is missing; refusing to delete an unverified archive.", "Faltam metadados do backup; o arquivo não verificado não será excluído."); Error("Backup metadata changed; refusing to delete the archive.", "Os metadados do backup foram alterados; o arquivo não será excluído."); Error("Test file contents do not match.", "O conteúdo do arquivo de teste não corresponde ao esperado."); Error("Sync error", "Erro de sincronização"); Error("Error updating playtime", "Erro ao atualizar o tempo de jogo"); Error("Configure your username and password first.", "Configure primeiro seu usuário e senha."); Error("Close Steam completely, including from the system tray, before applying playtime.", "Feche completamente a Steam, inclusive na bandeja, antes de aplicar o tempo de jogo."); Error("Exactly one local Steam account with shortcuts is required for this operation.", "Esta operação exige exatamente uma conta local da Steam com atalhos."); Error("No shortcuts need updating.", "Nenhum atalho precisa ser atualizado."); Error("Steam was opened; no changes were made.", "A Steam foi aberta; nenhuma alteração foi feita."); Error("The Steam file changed during the operation; please try again.", "O arquivo da Steam mudou durante a operação; tente novamente."); Error("Invalid playtime response from Phalk Profiles. The server API may need updating.", "Resposta de tempo de jogo inválida do Phalk Profiles. A API do servidor pode precisar de atualização."); Error("Invalid playtime response from Phalk Profiles.", "Resposta de tempo de jogo inválida do Phalk Profiles."); Error("Could not sign in to Phalk Profiles to read existing playtime.", "Não foi possível entrar no Phalk Profiles para ler o tempo de jogo existente."); Error("Phalk Profiles did not return profile data.", "O Phalk Profiles não retornou os dados do perfil."); Error("The returned profile does not match the configured username.", "O perfil retornado não corresponde ao usuário configurado."); Error("The profile game list is invalid.", "A lista de jogos do perfil é inválida."); Error("Phalk Profiles did not confirm the synchronization.", "O Phalk Profiles não confirmou a sincronização.");
        }
        static void Add(string pt, string en) { English[pt] = en; }
        static void Error(string en, string pt) { PortugueseErrors[en] = pt; }
        public static void Initialize(string directory = null, CultureInfo culture = null)
        {
            systemCulture = culture ?? CultureInfo.CurrentUICulture;
            string root = directory ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "PhalkProfilesStandalone");
            filePath = Path.Combine(root, "language.txt"); preference = "system";
            try { if (File.Exists(filePath)) { string value = File.ReadAllText(filePath).Trim(); if (value == "system" || value == "pt-BR" || value == "en") preference = value; } } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
        public static void Set(string value)
        {
            if (value != "system" && value != "pt-BR" && value != "en") throw new ArgumentException("Unsupported language.");
            if (filePath == null) Initialize();
            Directory.CreateDirectory(Path.GetDirectoryName(filePath));
            string temp = filePath + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try { File.WriteAllText(temp, value, new UTF8Encoding(false)); if (File.Exists(filePath)) File.Replace(temp, filePath, null); else File.Move(temp, filePath); preference = value; }
            finally { if (File.Exists(temp)) File.Delete(temp); }
        }
        public static string T(string value)
        {
            if (value == null) return null;
            string result;
            if (IsPortuguese) { if (PortugueseErrors.TryGetValue(value, out result)) return result; }
            else { if (English.TryGetValue(value, out result)) return result; }
            return value;
        }
        public static string TranslateDynamic(string value)
        {
            if (value == null) return null;
            if (value.StartsWith("Saved to ", StringComparison.Ordinal)) return value.StartsWith("Saved to Local folder", StringComparison.Ordinal) ? Format("Backup realizado.", "Backup completed.") : Format("Cloud Backup realizado.", "Cloud backup completed.");
            string exact = T(value); if (exact != value) return exact;
            if (IsPortuguese) {
                if (value.StartsWith("Pending upload —", StringComparison.Ordinal)) return "Backup pendente —" + value.Substring("Pending upload —".Length);
                if (value.StartsWith("Pending upload: ", StringComparison.Ordinal)) return "Backup pendente: " + TranslateDynamic(value.Substring("Pending upload: ".Length));
                if (value == "Pending upload") return "Backup pendente";
                foreach (var pair in PortuguesePrefixes) if (value.StartsWith(pair.Key, StringComparison.Ordinal)) return pair.Value + value.Substring(pair.Key.Length);
                return value;
            }
            foreach (var pair in EnglishPrefixes) if (value.StartsWith(pair.Key, StringComparison.Ordinal)) return pair.Value + value.Substring(pair.Key.Length);
            var sync = Regex.Match(value, @"^(\d+) jogo\(s\) sincronizado\(s\) às (.+)\.$");
            if (sync.Success) return sync.Groups[1].Value + " game(s) synced at " + sync.Groups[2].Value + ".";
            return value;
        }
        public static string Format(string pt, string en, params object[] args) { return String.Format(IsPortuguese ? pt : en, args); }
        public static string Reason(string reason)
        {
            if (!IsPortuguese && reason != null) return reason.Replace("Catálogo de saves", "Save locations catalog").Replace("Comunidade (não verificado)", "Community (unverified)");
            if (!IsPortuguese || reason == null) return reason;
            if (reason == "Created") return "Criado";
            if (reason == "Modified") return "Modificado";
            if (reason == "Renamed") return "Renomeado";
            if (reason == "Recovered by modification time") return "Recuperado pela data de modificação";
            return reason;
        }
        public static void Apply(Control control)
        {
            if (!(control is TextBoxBase) && !(control is ComboBox) && !(control is ListBox) && !(control is ListView)) control.Text = TranslateDynamic(control.Text);
            var list = control as ListView; if (list != null) foreach (ColumnHeader column in list.Columns) column.Text = T(column.Text);
            var menu = control as ToolStrip; if (menu != null) foreach (ToolStripItem item in menu.Items) item.Text = T(item.Text);
            foreach (Control child in control.Controls) Apply(child);
        }
        public static DialogResult Show(string text, string caption) { return MessageBox.Show(TranslateDynamic(text), TranslateDynamic(caption)); }
        public static DialogResult Show(string text, string caption, MessageBoxButtons buttons) { return MessageBox.Show(TranslateDynamic(text), TranslateDynamic(caption), buttons); }
        public static DialogResult Show(string text, string caption, MessageBoxButtons buttons, MessageBoxIcon icon) { return MessageBox.Show(TranslateDynamic(text), TranslateDynamic(caption), buttons, icon); }
        public static DialogResult Show(IWin32Window owner, string text) { return MessageBox.Show(owner, TranslateDynamic(text)); }
        public static DialogResult Show(IWin32Window owner, string text, string caption) { return MessageBox.Show(owner, TranslateDynamic(text), TranslateDynamic(caption)); }
        public static DialogResult Show(IWin32Window owner, string text, string caption, MessageBoxButtons buttons) { return MessageBox.Show(owner, TranslateDynamic(text), TranslateDynamic(caption), buttons); }
        public static DialogResult Show(IWin32Window owner, string text, string caption, MessageBoxButtons buttons, MessageBoxIcon icon) { return MessageBox.Show(owner, TranslateDynamic(text), TranslateDynamic(caption), buttons, icon); }
    }
}
