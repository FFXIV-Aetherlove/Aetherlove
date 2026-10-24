using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using AetherOS.Sdk;

namespace AetherOS.Apps.VenueGames.Localization;

internal static partial class UiText
{
    private sealed record Entry(string Key, string[] Text, Regex? Pattern);
    private static readonly string[] Languages = ["en", "de", "es", "fr", "pt", "ru"];
    private static readonly Entry[] Entries =
    [
        E("step_game", "1  Game", "1  Spiel", "1  Juego", "1  Jeu", "1  Jogo", "1  Игра"),
        E("step_players", "2  Players", "2  Spieler", "2  Jugadores", "2  Joueurs", "2  Jogadores", "2  Игроки"),
        E("play_in", "Play in", "Spielen in", "Jugar en", "Jouer dans", "Jogar em", "Канал игры"),
        E("whisper", "Whisper", "Flüstern", "Susurro", "Murmure", "Sussurro", "Личные сообщения"),
        E("party", "Party", "Gruppe", "Grupo", "Équipe", "Grupo", "Группа"),
        E("yell", "Yell", "Rufen", "Gritar", "Crier", "Gritar", "Крик"),
        E("shout", "Shout", "Schreien", "Pregonar", "Hurler", "Bradar", "Общий крик"),
        E("start_post", "Start post", "Startnachricht", "Mensaje inicial", "Message de départ", "Mensagem inicial", "Сообщение о начале"),
        E("short", "Short", "Kurz", "Breve", "Court", "Curta", "Кратко"),
        E("with_rules", "With rules", "Mit Regeln", "Con reglas", "Avec les règles", "Com regras", "С правилами"),
        E("next_players", "Next: players", "Weiter zu Spielern", "Elegir jugadores", "Choisir les joueurs", "Escolher jogadores", "Выбрать игроков"),
        E("player", "Player", "Spieler", "Jugador", "Joueur", "Jogador", "Игрок"),
        E("players_count", "Players ({0})", "Spieler ({0})", "Jugadores ({0})", "Joueurs ({0})", "Jogadores ({0})", "Игроки ({0})"),
        E("players_capacity", "Players ({0} of {1})", "Spieler ({0} von {1})", "Jugadores ({0} de {1})", "Joueurs ({0} sur {1})", "Jogadores ({0} de {1})", "Игроки ({0} из {1})"),
        E("pick_one", "Pick the one player who plays against the house.", "Wähle den Spieler gegen die Bank.", "Elige quién juega contra la banca.", "Choisissez qui joue contre la banque.", "Escolhe quem joga contra a banca.", "Выбери игрока против заведения."),
        E("pick_two", "Pick 2 players.", "Wähle 2 Spieler.", "Elige 2 jugadores.", "Choisissez 2 joueurs.", "Escolhe 2 jogadores.", "Выбери 2 игроков."),
        E("pick_range", "Pick {0} to {1} players.", "Wähle {0} bis {1} Spieler.", "Elige entre {0} y {1} jugadores.", "Choisissez de {0} à {1} joueurs.", "Escolhe entre {0} e {1} jogadores.", "Выбери от {0} до {1} игроков."),
        E("im_playing", "I'm playing (I go last)", "Ich spiele mit (zuletzt)", "Yo juego (voy al final)", "Je joue (en dernier)", "Eu jogo (por último)", "Я играю последним"),
        E("target", "Add my target: {0}", "Ziel hinzufügen: {0}", "Añadir objetivo: {0}", "Ajouter la cible : {0}", "Adicionar alvo: {0}", "Добавить цель: {0}"),
        E("whole_party", "Add my whole party", "Meine Gruppe hinzufügen", "Añadir todo mi grupo", "Ajouter toute mon équipe", "Adicionar todo o grupo", "Добавить всю группу"),
        E("from_party", "From my party", "Aus meiner Gruppe", "De mi grupo", "De mon équipe", "Do meu grupo", "Из моей группы"),
        E("type_name", "Or type a name (Name@World)", "Name eingeben (Name@Welt)", "Nombre (Nombre@Mundo)", "Nom (Nom@Monde)", "Nome (Nome@Mundo)", "Имя (Имя@Мир)"),
        E("add", "Add", "Hinzufügen", "Añadir", "Ajouter", "Adicionar", "Добавить"),
        E("none_picked", "Nobody is picked yet.", "Noch niemand gewählt.", "Aún no hay nadie elegido.", "Personne n'est encore choisi.", "Ainda não escolheste ninguém.", "Пока никто не выбран."),
        E("remove", "Remove", "Entfernen", "Quitar", "Retirer", "Remover", "Убрать"),
        E("shuffle", "Shuffle the order", "Reihenfolge mischen", "Mezclar el orden", "Mélanger l'ordre", "Baralhar a ordem", "Перемешать порядок"),
        E("start", "Start", "Starten", "Empezar", "Commencer", "Começar", "Начать"),
        E("offline_start", "Start (posting only works in the game)", "Ohne Chat starten", "Empezar sin publicar", "Commencer sans publier", "Começar sem publicar", "Начать без отправки в чат"),
        E("max_players", "This game takes at most {0}.", "Höchstens {0} Spieler.", "Máximo {0} jugadores.", "{0} joueurs au maximum.", "Máximo de {0} jogadores.", "Не более {0} игроков."),
        E("max_players_full", "This game takes at most {0} players.", "Höchstens {0} Spieler.", "Máximo {0} jugadores.", "{0} joueurs au maximum.", "Máximo de {0} jogadores.", "Не более {0} игроков."),
        E("seat_one", "Seat a player first.", "Wähle zuerst einen Spieler.", "Elige primero un jugador.", "Choisissez d'abord un joueur.", "Escolhe primeiro um jogador.", "Сначала выбери игрока."),
        E("seat_min", "Seat at least {0} players.", "Wähle mindestens {0} Spieler.", "Elige al menos {0} jugadores.", "Choisissez au moins {0} joueurs.", "Escolhe pelo menos {0} jogadores.", "Выбери хотя бы {0} игроков."),
        E("channel_whisper", "The app sends each post to the players as a whisper. Players roll with /random while nearby.", "Nachrichten gehen an die Spieler per Flüstern. Sie würfeln in der Nähe mit /random.", "Cada mensaje se susurra a los jugadores. Tiran con /random estando cerca.", "Les messages sont envoyés en murmure. Les joueurs lancent avec /random à proximité.", "As mensagens são enviadas por sussurro. Os jogadores usam /random por perto.", "Сообщения отправляются игрокам лично. Игроки рядом бросают через /random."),
        E("channel_party", "The app posts in party chat. Players roll with /dice.", "Nachrichten gehen in den Gruppenchat. Spieler würfeln mit /dice.", "Se publica en el chat de grupo. Los jugadores tiran con /dice.", "Les messages vont dans le chat d'équipe. Les joueurs lancent avec /dice.", "As mensagens vão para o chat de grupo. Os jogadores usam /dice.", "Сообщения идут в чат группы. Игроки бросают через /dice."),
        E("channel_yell", "The app yells each post. Anyone nearby can join by rolling /random.", "Nachrichten werden gerufen. Jeder in der Nähe kann mit /random mitspielen.", "Los mensajes se gritan. Quien esté cerca puede unirse con /random.", "Les messages sont criés. Toute personne à proximité peut rejoindre avec /random.", "As mensagens são gritadas. Quem estiver perto pode entrar com /random.", "Сообщения идут в крик. Любой рядом может присоединиться через /random."),
        E("channel_shout", "The app shouts each post. Anyone nearby can join by rolling /random.", "Nachrichten werden geschrien. Jeder in der Nähe kann mit /random mitspielen.", "Los mensajes se pregonan. Quien esté cerca puede unirse con /random.", "Les messages sont hurlés. Toute personne à proximité peut rejoindre avec /random.", "As mensagens são bradadas. Quem estiver perto pode entrar com /random.", "Сообщения идут в общий крик. Любой рядом может присоединиться через /random."),
        E("mode", "Mode", "Modus", "Modo", "Mode", "Modo", "Режим"),
        E("range", "Range", "Bereich", "Rango", "Plage", "Intervalo", "Диапазон"),
        E("length", "Length", "Länge", "Duración", "Durée", "Duração", "Длительность"),
        E("one_flip", "1 flip", "1 Wurf", "1 tirada", "1 lancer", "1 lançamento", "1 бросок"),
        E("best_three", "Best of 3", "Best of 3", "Al mejor de 3", "Meilleur des 3", "Melhor de 3", "До 2 побед"),
        E("best_five", "Best of 5", "Best of 5", "Al mejor de 5", "Meilleur des 5", "Melhor de 5", "До 3 побед"),
        E("first_bang", "First bang", "Erster Knall", "Primer disparo", "Premier bang", "Primeiro disparo", "Первый выстрел"),
        E("last_standing", "Last standing", "Letzter übrig", "Último en pie", "Dernier debout", "Último de pé", "До последнего"),
        E("rising_danger", "Rising danger", "Steigende Gefahr", "Peligro creciente", "Danger croissant", "Perigo crescente", "Растущий риск"),
        E("bang_start", "Bang numbers at the start", "Knallzahlen am Anfang", "Números letales al inicio", "Numéros fatals au départ", "Números fatais no início", "Опасных чисел в начале"),
        E("starting_number", "Starting number (2 to {0})", "Startzahl (2 bis {0})", "Número inicial (2 a {0})", "Nombre initial (2 à {0})", "Número inicial (2 a {0})", "Начальное число (2–{0})"),
        E("streak_target", "Right calls in a row to win", "Richtige Tipps in Folge", "Aciertos seguidos para ganar", "Bons choix de suite pour gagner", "Acertos seguidos para ganhar", "Угадать подряд для победы"),
        E("allow_exact", "Allow an exact call", "Exakten Tipp erlauben", "Permitir apostar por empate", "Autoriser le choix exact", "Permitir escolha exata", "Разрешить точное совпадение"),
        E("roll_range", "Roll range (2 to {0})", "Würfelbereich (2 bis {0})", "Rango del dado (2 a {0})", "Plage du dé (2 à {0})", "Intervalo do dado (2 a {0})", "Диапазон броска (2–{0})"),
        E("rule", "Rule", "Regel", "Regla", "Règle", "Regra", "Правило"),
        E("lowest", "Lowest", "Niedrigster", "Menor", "Plus bas", "Menor", "Меньший"),
        E("highest", "Highest", "Höchster", "Mayor", "Plus haut", "Maior", "Больший"),
        E("bottom_x", "Bottom X", "Unterste X", "X menores", "X plus bas", "X menores", "X меньших"),
        E("closest", "Closest", "Nächster", "Más cercano", "Plus proche", "Mais próximo", "Ближайший"),
        E("cut_players", "Players cut each round", "Spieler raus pro Runde", "Eliminados por ronda", "Éliminés par manche", "Eliminados por ronda", "Выбывают за раунд"),
        E("target_number", "Target number", "Zielzahl", "Número objetivo", "Nombre cible", "Número alvo", "Целевое число"),
        E("current_number", "Current number", "Aktuelle Zahl", "Número actual", "Nombre actuel", "Número atual", "Текущее число"),
        E("current_streak", "Current number ({0} of {1} right)", "Aktuelle Zahl ({0} von {1} richtig)", "Número actual ({0} de {1} aciertos)", "Nombre actuel ({0} sur {1} corrects)", "Número atual ({0} de {1} certos)", "Текущее число (угадано {0} из {1})"),
        E("round", "Round {0}", "Runde {0}", "Ronda {0}", "Manche {0}", "Ronda {0}", "Раунд {0}"),
        E("round_running", "Round {0} is running", "Runde {0} läuft", "Ronda {0} en curso", "Manche {0} en cours", "Ronda {0} a decorrer", "Идёт раунд {0}"),
        E("round_not_started", "Round {0} has not started", "Runde {0} nicht gestartet", "Ronda {0} sin empezar", "Manche {0} pas commencée", "Ronda {0} por começar", "Раунд {0} ещё не начался"),
        E("bang_number", "Bang on {0} of {1}", "Knall bei {0} von {1}", "Disparo con {0} de {1}", "Bang sur {0} parmi {1}", "Disparo em {0} de {1}", "Выстрел на {0} из {1}"),
        E("one_flip_board", "One flip", "Ein Wurf", "Una tirada", "Un lancer", "Um lançamento", "Один бросок"),
        E("first_to", "First to {0}", "Zuerst {0}", "Primero a {0}", "Premier à {0}", "Primeiro a {0}", "До {0} побед"),
        E("heads", "Heads", "Kopf", "Cara", "Face", "Cara", "Орёл"),
        E("tails", "Tails", "Zahl", "Cruz", "Pile", "Coroa", "Решка"),
        E("higher", "Higher", "Höher", "Mayor", "Plus", "Maior", "Больше"),
        E("lower", "Lower", "Tiefer", "Menor", "Moins", "Menor", "Меньше"),
        E("exact", "Exact", "Genau", "Igual", "Exact", "Exato", "Ровно"),
        E("rolling", "Rolling...", "Würfeln...", "Tirando...", "Lancer...", "A lançar...", "Бросок..."),
        E("call_first", "Pick your call first", "Tippe zuerst", "Elige primero", "Choisissez d'abord", "Escolhe primeiro", "Сначала выбери исход"),
        E("roll", "Roll", "Würfeln", "Tirar", "Lancer", "Lançar", "Бросить"),
        E("roll_max", "Roll 1-{0}", "Würfle 1–{0}", "Tira 1–{0}", "Lancez 1–{0}", "Lança 1–{0}", "Бросить 1–{0}"),
        E("following", "{0} runs this game. Your app follows along.", "{0} leitet. Deine App verfolgt das Spiel.", "{0} dirige. Tu app sigue la partida.", "{0} dirige. Votre app suit la partie.", "{0} dirige. A tua app acompanha o jogo.", "{0} ведёт игру. Приложение следит за ней."),
        E("tell", "Tell {0}", "{0} erinnern", "Avisar a {0}", "Prévenir {0}", "Avisar {0}", "Напомнить: {0}"),
        E("offline_post", "Posting and rolling only work in the game.", "Chat und Würfeln gehen nur im Spiel.", "Solo puedes publicar y tirar dentro del juego.", "Le chat et les lancers fonctionnent en jeu.", "Só podes publicar e lançar dentro do jogo.", "Отправка и броски доступны только в игре."),
        E("all_roll", "Everyone rolls", "Alle würfeln", "Todos tiran", "Tout le monde lance", "Todos lançam", "Бросают все"),
        E("round_ready", "Round {0} is ready", "Runde {0} ist bereit", "Ronda {0} preparada", "Manche {0} prête", "Ronda {0} pronta", "Раунд {0} готов"),
        E("your_turn", "Your turn", "Du bist dran", "Tu turno", "Votre tour", "A tua vez", "Твой ход"),
        E("turn", "{0}'s turn", "{0} ist dran", "Turno de {0}", "Tour de {0}", "Vez de {0}", "Ход: {0}"),
        E("stop_round", "Stop round {0}", "Runde {0} beenden", "Cerrar ronda {0}", "Fermer la manche {0}", "Fechar ronda {0}", "Закрыть раунд {0}"),
        E("start_round", "Start round {0}", "Runde {0} starten", "Empezar ronda {0}", "Commencer la manche {0}", "Começar ronda {0}", "Начать раунд {0}"),
        E("stop_hint", "Stop ends the round. Anyone without a roll is out.", "Beenden schließt die Runde. Wer nicht gewürfelt hat, scheidet aus.", "Cerrar termina la ronda. Quien no haya tirado queda fuera.", "Fermer termine la manche. Sans lancer, on est éliminé.", "Fechar termina a ronda. Quem não lançou fica de fora.", "Закрытие завершает раунд. Кто не бросил, выбывает."),
        E("your_call", "Your call:", "Dein Tipp:", "Tu elección:", "Votre choix :", "A tua escolha:", "Твой выбор:"),
        E("their_call", "What did {0} call?", "Was hat {0} getippt?", "¿Qué eligió {0}?", "Qu'a choisi {0} ?", "O que escolheu {0}?", "Что выбрал {0}?"),
        E("result", "Result", "Ergebnis", "Resultado", "Résultat", "Resultado", "Результат"),
        E("ended", "The host ended the game.", "Der Gastgeber hat das Spiel beendet.", "El anfitrión terminó el juego.", "L'hôte a terminé la partie.", "O anfitrião terminou o jogo.", "Ведущий завершил игру."),
        E("leave", "Leave", "Verlassen", "Salir", "Quitter", "Sair", "Выйти"),
        E("post_result", "Post the result", "Ergebnis posten", "Publicar resultado", "Publier le résultat", "Publicar resultado", "Отправить результат"),
        E("play_again", "Play again", "Noch einmal", "Jugar otra vez", "Rejouer", "Jogar outra vez", "Сыграть ещё"),
        E("change_setup", "Change the setup", "Einstellungen ändern", "Cambiar ajustes", "Modifier les réglages", "Alterar opções", "Изменить настройки"),
        E("won", "You won", "Du hast gewonnen", "Has ganado", "Vous avez gagné", "Ganhaste", "Ты выиграл"),
        E("lost", "You lost", "Du hast verloren", "Has perdido", "Vous avez perdu", "Perdeste", "Ты проиграл"),
        E("house_winner", "Winner: the house", "Die Bank gewinnt", "Gana la banca", "La banque gagne", "A banca ganha", "Победило заведение"),
        E("no_winner", "No winner", "Kein Gewinner", "Sin ganador", "Aucun gagnant", "Sem vencedor", "Нет победителя"),
        E("winner", "Winner: {0}", "Gewinner: {0}", "Ganador: {0}", "Gagnant : {0}", "Vencedor: {0}", "Победитель: {0}"),
        E("winners", "Winners: {0}", "Gewinner: {0}", "Ganadores: {0}", "Gagnants : {0}", "Vencedores: {0}", "Победители: {0}"),
        E("none_rolled", "Nobody has rolled yet.", "Noch niemand hat gewürfelt.", "Aún no ha tirado nadie.", "Personne n'a encore lancé.", "Ainda ninguém lançou.", "Пока никто не бросил."),
        E("latest", "Latest", "Zuletzt", "Reciente", "Derniers événements", "Recentes", "Последние события"),
        E("log_empty", "Rolls from chat show up here.", "Chatwürfe erscheinen hier.", "Aquí aparecen las tiradas del chat.", "Les lancers du chat apparaissent ici.", "Os lançamentos do chat aparecem aqui.", "Здесь появятся броски из чата."),
        E("show_less", "Show less", "Weniger anzeigen", "Mostrar menos", "Afficher moins", "Mostrar menos", "Свернуть"),
        E("full_log", "Show the whole log", "Gesamten Verlauf zeigen", "Ver todo el registro", "Afficher tout le journal", "Ver todo o registo", "Весь журнал"),
        E("more", "More", "Mehr", "Más", "Plus", "Mais", "Дополнительно"),
        E("hide_manual", "Hide hand entry", "Handeingabe ausblenden", "Ocultar entrada manual", "Masquer la saisie", "Ocultar entrada manual", "Скрыть ручной ввод"),
        E("manual", "Enter a roll by hand", "Wurf von Hand eingeben", "Introducir tirada", "Saisir un lancer", "Introduzir lançamento", "Ввести бросок"),
        E("leave_game", "Leave the game", "Spiel verlassen", "Salir del juego", "Quitter la partie", "Sair do jogo", "Выйти из игры"),
        E("end_game", "End the game", "Spiel beenden", "Terminar el juego", "Terminer la partie", "Terminar o jogo", "Завершить игру"),
        E("none_in_game", "Nobody is in the game yet.", "Noch niemand spielt mit.", "Aún no hay jugadores.", "Personne ne joue encore.", "Ainda não há jogadores.", "В игре пока никого нет."),
        E("manual_hint", "For a roll the reader missed.", "Für einen nicht erkannten Wurf.", "Para una tirada que no se detectó.", "Pour un lancer non détecté.", "Para um lançamento não detetado.", "Для пропущенного броска."),
        E("back", "Back", "Zurück", "Atrás", "Retour", "Voltar", "Назад"),
        E("out", "Out", "Raus", "Fuera", "Éliminé", "Fora", "Выбыл"),
        E("lost_status", "Lost", "Verloren", "Perdió", "Perdu", "Perdeu", "Проиграл"),
        E("score_of", "{0} of {1}", "{0} von {1}", "{0} de {1}", "{0} sur {1}", "{0} de {1}", "{0} из {1}"),
        E("score_to", "{0} to {1}", "{0} zu {1}", "{0} a {1}", "{0} à {1}", "{0} a {1}", "{0} : {1}"),
        E("join", "Join", "Beitreten", "Unirse", "Rejoindre", "Entrar", "Присоединиться"),
        E("watch", "Watch", "Zusehen", "Mirar", "Regarder", "Assistir", "Наблюдать"),
        E("not_now", "Not now", "Nicht jetzt", "Ahora no", "Pas maintenant", "Agora não", "Не сейчас"),
        E("invite", "Do you want to join {0}'s {1}?", "Bei {0} mitspielen: {1}?", "¿Unirte a {1} de {0}?", "Rejoindre {1} de {0} ?", "Entrar em {1} de {0}?", "Присоединиться к игре «{1}»? Ведущий: {0}."),
        E("invite_open", "Anyone who rolls in round 1 is in. Your roll also joins you here.", "Ein Wurf in Runde 1 reicht zum Beitreten. Auch deine App folgt dann.", "Quien tira en la ronda 1 entra. Tu tirada también te une aquí.", "Un lancer à la manche 1 suffit. Votre app rejoint aussi la partie.", "Quem lança na ronda 1 entra. O teu lançamento também te junta aqui.", "Брось в первом раунде, чтобы войти. Приложение тоже присоединится."),
        E("invite_players", "Players: {0}.", "Spieler: {0}.", "Jugadores: {0}.", "Joueurs : {0}.", "Jogadores: {0}.", "Игроки: {0}."),
        E("invite_watch", "You are not one of the players. You can watch the game.", "Du bist nicht in der Spielerliste. Du kannst zusehen.", "No estás entre los jugadores. Puedes mirar la partida.", "Vous n'êtes pas dans la liste. Vous pouvez regarder.", "Não estás na lista de jogadores. Podes assistir.", "Тебя нет в списке игроков. Можно наблюдать."),
        E("help_title", "How to host", "So leitest du ein Spiel", "Cómo organizar un juego", "Comment organiser une partie", "Como organizar um jogo", "Как провести игру"),
        E("help_setup", "Choose a game, set its rules, then pick the players.", "Wähle ein Spiel, passe die Regeln an und wähle die Spieler.", "Elige un juego, ajusta sus reglas y elige a los jugadores.", "Choisissez un jeu, réglez ses règles, puis choisissez les joueurs.", "Escolhe um jogo, ajusta as regras e escolhe os jogadores.", "Выбери игру, настрой правила и добавь игроков."),
        E("help_phone", "Only the host needs the phone. Players roll in FFXIV chat.", "Nur der Gastgeber braucht das Telefon. Die Spieler würfeln im FFXIV-Chat.", "Solo el anfitrión necesita el teléfono. Los jugadores tiran en el chat de FFXIV.", "Seul l'hôte a besoin du téléphone. Les joueurs lancent dans le chat de FFXIV.", "Só o anfitrião precisa do telefone. Os jogadores lançam no chat de FFXIV.", "Телефон нужен только ведущему. Игроки бросают в чате FFXIV."),
        E("help_posting", "Start posts the game. Tell reminds the next player. Nothing posts automatically.", "Start sendet die Spielnachricht. Erinnern fordert den nächsten Spieler auf. Nichts wird automatisch gesendet.", "Empezar publica el juego. Avisar recuerda al siguiente jugador su turno. Nada se publica automáticamente.", "Commencer annonce la partie. Prévenir rappelle son tour au joueur. Rien n'est envoyé automatiquement.", "Começar anuncia o jogo. Avisar lembra o próximo jogador da sua vez. Nada é enviado automaticamente.", "«Начать» объявляет игру. «Напомнить» зовёт следующего игрока. Автоматической отправки нет."),
        E("help_multi", "Blackjack is dealt by the app and needs a signed-in phone. Bingo and Poker are previews.", "Blackjack wird von der App gegeben und braucht ein angemeldetes Telefon. Bingo und Poker sind Vorschauen.", "La app reparte el Blackjack y necesita un teléfono con sesión iniciada. Bingo y Póquer son vistas previas.", "L'application distribue le Blackjack et demande un téléphone connecté. Bingo et Poker sont des aperçus.", "A app dá as cartas do Blackjack e precisa de um telefone com sessão iniciada. Bingo e Póquer são pré-visualizações.", "Блэкджек раздаёт приложение, нужен телефон со входом в аккаунт. Бинго и покер пока только в меню."),
        E("close", "Close", "Schließen", "Cerrar", "Fermer", "Fechar", "Закрыть"),
    ];

    private static readonly Entry[] AllEntries = Entries.Concat(GameEntries()).Concat(LogEntries()).Concat(BlackjackEntries()).ToArray();
    private static readonly IReadOnlyDictionary<string, Entry> Exact = AllEntries
        .Where(entry => entry.Pattern is null).ToDictionary(entry => entry.Text[0], StringComparer.Ordinal);
    private static readonly Entry[] Templates = AllEntries.Where(entry => entry.Pattern is not null)
        .OrderByDescending(entry => entry.Key.StartsWith("os.venuegames_ui_log_roll", StringComparison.Ordinal))
        .ThenByDescending(entry => entry.Text[0].Length).ToArray();
    private static readonly Dictionary<string, string> Cache = new(StringComparer.Ordinal);

    private static Entry E(string key, params string[] text)
    {
        var template = text[0];
        Regex? pattern = null;
        if (template.Contains("{0}", StringComparison.Ordinal))
        {
            var builder = new StringBuilder("^");
            var position = 0;
            foreach (Match match in Regex.Matches(template, @"\{(\d+)\}"))
            {
                builder.Append(Regex.Escape(template[position..match.Index]));
                var index = match.Groups[1].Value;
                var argument = key switch
                {
                    "score_of" or "score_to" or "round" => @"\d+",
                    "coin_win" or "coin_house" or "coin_right" or "coin_wrong" when index == "0" => "Heads|Tails",
                    _ when key.StartsWith("log_roll", StringComparison.Ordinal) && index == "1" =>
                        @"\d+(?: \(1-\d+\))?(?: \(entered by hand\))?",
                    _ => ".+?",
                };
                builder.Append("(?<v").Append(index).Append('>').Append(argument).Append(')');
                position = match.Index + match.Length;
            }
            builder.Append(Regex.Escape(template[position..])).Append('$');
            pattern = new Regex(builder.ToString(), RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(20));
        }
        return new Entry("os.venuegames_ui_" + key, text, pattern);
    }

    internal static IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>> Merge(
        IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>> source)
    {
        var result = new Dictionary<string, IReadOnlyDictionary<string, string>>();
        for (var language = 0; language < Languages.Length; language++)
        {
            var pack = new Dictionary<string, string>(source[Languages[language]]);
            foreach (var entry in AllEntries)
            {
                pack[entry.Key] = entry.Text[language];
            }
            result[Languages[language]] = pack;
        }
        return result;
    }

    internal static string T(OsAppContext ctx, string source)
    {
        if (source.Length == 0 || ctx.Culture.TwoLetterISOLanguageName == "en")
        {
            return source;
        }
        var cacheKey = ctx.Culture.Name + "\0" + source;
        if (Cache.TryGetValue(cacheKey, out var cached))
        {
            return cached;
        }
        var translated = Resolve(ctx, source);
        if (Cache.Count >= 2048)
        {
            Cache.Clear();
        }
        Cache[cacheKey] = translated;
        return translated;
    }

    private static string Resolve(OsAppContext ctx, string source)
    {
        if (Exact.TryGetValue(source, out var exact))
        {
            return ctx.Localize(exact.Key);
        }
        foreach (var entry in Templates)
        {
            var match = entry.Pattern!.Match(source);
            if (!match.Success)
            {
                continue;
            }
            var values = new object[match.Groups.Count - 1];
            for (var i = 0; i < values.Length; i++)
            {
                var value = match.Groups["v" + i].Value;
                values[i] = TranslateArgument(ctx, entry.Key, i, value);
            }
            return string.Format(ctx.Culture, ctx.Localize(entry.Key), values);
        }
        return source;
    }
}
