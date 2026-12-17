using AetherOS.Sdk;

namespace AetherOS.Apps.VenueGames.Localization;

internal static partial class UiText
{
    private static Entry[] GameEntries() =>
    [
        E("rules_dr", "Two players take turns. The first rolls up to {0}. Each next roll goes up to the last number. Whoever rolls a 1 loses.",
            "Zwei Spieler würfeln abwechselnd. Der erste Wurf geht bis {0}. Danach gilt die letzte Zahl als Obergrenze. Wer eine 1 würfelt, verliert.",
            "Dos jugadores se turnan. La primera tirada llega hasta {0}. Cada tirada usa el último número como límite. Quien saque un 1 pierde.",
            "Deux joueurs lancent à tour de rôle. Le premier lancer va jusqu'à {0}. Le dernier nombre devient la limite suivante. Un 1 fait perdre.",
            "Dois jogadores lançam à vez. O primeiro lançamento vai até {0}. O último número passa a ser o limite seguinte. Quem tirar 1 perde.",
            "Два игрока бросают по очереди. Первый бросок до {0}. Каждый результат задаёт предел следующего броска. Кто выбросит 1, проиграет."),
        E("rules_cf_one", "One player against the house. Call heads or tails, then roll a 2-sided die. A 1 is heads and a 2 is tails. A right call wins.",
            "Ein Spieler spielt gegen die Bank. Wähle Kopf oder Zahl und würfle bis 2. Bei 1 fällt Kopf, bei 2 Zahl. Ein richtiger Tipp gewinnt.",
            "Un jugador contra la banca. Elige cara o cruz y tira hasta 2. El 1 es cara y el 2 es cruz. Si aciertas, ganas.",
            "Un joueur contre la banque. Choisissez face ou pile, puis lancez jusqu'à 2. Le 1 vaut face, le 2 vaut pile. Un bon choix gagne.",
            "Um jogador contra a banca. Escolhe cara ou coroa e lança até 2. O 1 é cara e o 2 é coroa. Se acertares, ganhas.",
            "Один игрок против заведения. Выбери орла или решку и брось до 2. Орёл выпадает на 1, решка на 2. Угадаешь и выиграешь."),
        E("rules_cf_series", "One player against the house. Call heads or tails, then roll a 2-sided die. A 1 is heads and a 2 is tails. A right call scores for you, a wrong call for the house. First to {0} wins.",
            "Ein Spieler gegen die Bank. Wähle Kopf oder Zahl und würfle bis 2. Bei 1 fällt Kopf, bei 2 Zahl. Richtig gibt dir einen Punkt, falsch der Bank. Wer zuerst {0} Punkte hat, gewinnt.",
            "Un jugador contra la banca. Elige cara o cruz y tira hasta 2. El 1 es cara y el 2 es cruz. Un acierto te da un punto; un fallo se lo da a la banca. Gana quien llegue a {0}.",
            "Un joueur contre la banque. Choisissez face ou pile, puis lancez jusqu'à 2. Le 1 vaut face, le 2 vaut pile. Un bon choix vous donne un point, une erreur donne un point à la banque. Le premier à {0} gagne.",
            "Um jogador contra a banca. Escolhe cara ou coroa e lança até 2. O 1 é cara e o 2 é coroa. Um acerto dá-te um ponto; um erro dá um ponto à banca. Ganha quem chegar a {0}.",
            "Один игрок против заведения. Выбери орла или решку и брось до 2. Орёл на 1, решка на 2. Угадал, очко тебе. Ошибся, очко заведению. Побеждает первый с {0} очками."),
        E("rules_hl", "One player against the house. The first roll sets the number. Then call higher or lower and roll again. Get {0} right in a row to win. One wrong call loses. The same number again is a push: roll again.",
            "Ein Spieler gegen die Bank. Der erste Wurf legt die Zahl fest. Tippe höher oder tiefer und würfle erneut. Mit {0} richtigen Tipps in Folge gewinnst du. Ein falscher Tipp verliert. Bei gleicher Zahl würfelst du erneut.",
            "Un jugador contra la banca. La primera tirada fija el número. Elige mayor o menor y vuelve a tirar. Ganas con {0} aciertos seguidos. Un fallo pierde. Si sale el mismo número, vuelve a tirar.",
            "Un joueur contre la banque. Le premier lancer fixe le nombre. Choisissez plus ou moins et relancez. Vous gagnez avec {0} bons choix de suite. Une erreur fait perdre. Le même nombre permet de relancer.",
            "Um jogador contra a banca. O primeiro lançamento fixa o número. Escolhe maior ou menor e lança outra vez. Ganhas com {0} acertos seguidos. Um erro perde. Se sair o mesmo número, lança outra vez.",
            "Один игрок против заведения. Первый бросок задаёт число. Выбери больше или меньше и брось снова. Угадай {0} раз подряд, чтобы победить. Одна ошибка означает проигрыш. Если число повторилось, брось ещё раз."),
        E("rules_rr_first", "Players take turns rolling a 6-sided die. A roll of {0} is a bang. The first player to hit a bang loses.",
            "Alle würfeln abwechselnd bis 6. Bei {0} knallt es. Wer zuerst einen Knall würfelt, verliert.",
            "Los jugadores tiran hasta 6 por turnos. Sacar {0} es un disparo. El primero que lo saque pierde.",
            "Les joueurs lancent à tour de rôle jusqu'à 6. Un {0} déclenche un bang. Le premier touché perd.",
            "Os jogadores lançam até 6 à vez. Tirar {0} é um disparo. O primeiro a tirá-lo perde.",
            "Игроки по очереди бросают до 6. На {0} звучит выстрел. Первый попавший под выстрел проигрывает."),
        E("rules_rr_last", "Players take turns rolling a 6-sided die. A roll of {0} is a bang and puts you out. The last player left wins.",
            "Alle würfeln abwechselnd bis 6. Bei {0} knallt es und du scheidest aus. Wer zuletzt übrig ist, gewinnt.",
            "Los jugadores tiran hasta 6 por turnos. Sacar {0} es un disparo y te elimina. Gana el último que quede.",
            "Les joueurs lancent à tour de rôle jusqu'à 6. Un {0} déclenche un bang et vous élimine. Le dernier joueur gagne.",
            "Os jogadores lançam até 6 à vez. Tirar {0} é um disparo e elimina-te. Ganha o último que ficar.",
            "Игроки по очереди бросают до 6. На {0} звучит выстрел, и игрок выбывает. Последний оставшийся побеждает."),
        E("rules_rr_rising", "Players take turns rolling a 6-sided die. A roll of {0} is a bang and puts you out. Each new round adds one more bang number. The last player left wins.",
            "Alle würfeln abwechselnd bis 6. Bei {0} knallt es und du scheidest aus. Jede Runde kommt eine Knallzahl hinzu. Wer zuletzt übrig ist, gewinnt.",
            "Los jugadores tiran hasta 6 por turnos. Sacar {0} es un disparo y te elimina. Cada ronda añade un número letal. Gana el último que quede.",
            "Les joueurs lancent à tour de rôle jusqu'à 6. Un {0} déclenche un bang et vous élimine. Chaque manche ajoute un numéro fatal. Le dernier joueur gagne.",
            "Os jogadores lançam até 6 à vez. Tirar {0} é um disparo e elimina-te. Cada ronda acrescenta um número fatal. Ganha o último que ficar.",
            "Игроки по очереди бросают до 6. На {0} звучит выстрел, и игрок выбывает. Каждый раунд добавляет опасное число. Последний оставшийся побеждает."),
        E("rules_br_low", "Press Start, and {0} rolls {1}. Press Stop to end the round. The lowest roll is out. Rounds go on until one player is left.",
            "Drücke Starten. Dann würfeln {0} mit {1}. Beenden schließt die Runde. Der niedrigste Wurf scheidet aus. Weiter, bis einer übrig ist.",
            "Pulsa Empezar y {0} tiran {1}. Pulsa Cerrar ronda para terminarla. La tirada menor queda fuera. Se repite hasta que quede uno.",
            "Appuyez sur Commencer. {0} lancent avec {1}. Appuyez sur Fermer la manche pour la terminer. Le plus petit lancer est éliminé. Continuez jusqu'au dernier joueur.",
            "Carrega em Começar e {0} lançam {1}. Carrega em Fechar ronda para a terminar. O menor lançamento fica de fora. Repete até sobrar um jogador.",
            "Нажми «Начать». Затем {0} бросают через {1}. Нажми «Закрыть раунд», чтобы завершить его. Наименьший результат выбывает. Раунды идут до последнего игрока."),
        E("rules_br_high", "Press Start, and {0} rolls {1}. Press Stop to end the round. The highest roll is out. Rounds go on until one player is left.",
            "Drücke Starten. Dann würfeln {0} mit {1}. Beenden schließt die Runde. Der höchste Wurf scheidet aus. Weiter, bis einer übrig ist.",
            "Pulsa Empezar y {0} tiran {1}. Pulsa Cerrar ronda para terminarla. La tirada mayor queda fuera. Se repite hasta que quede uno.",
            "Appuyez sur Commencer. {0} lancent avec {1}. Appuyez sur Fermer la manche pour la terminer. Le plus grand lancer est éliminé. Continuez jusqu'au dernier joueur.",
            "Carrega em Começar e {0} lançam {1}. Carrega em Fechar ronda para a terminar. O maior lançamento fica de fora. Repete até sobrar um jogador.",
            "Нажми «Начать». Затем {0} бросают через {1}. Нажми «Закрыть раунд», чтобы завершить его. Наибольший результат выбывает. Раунды идут до последнего игрока."),
        E("rules_br_bottom", "Press Start, and {0} rolls {1}. Press Stop to end the round. The {2} lowest rolls are out. Rounds go on until one player is left.",
            "Drücke Starten. Dann würfeln {0} mit {1}. Beenden schließt die Runde. Die {2} niedrigsten Würfe scheiden aus. Weiter, bis einer übrig ist.",
            "Pulsa Empezar y {0} tiran {1}. Pulsa Cerrar ronda para terminarla. Las {2} tiradas menores quedan fuera. Se repite hasta que quede uno.",
            "Appuyez sur Commencer. {0} lancent avec {1}. Appuyez sur Fermer la manche pour la terminer. Les {2} plus petits lancers sont éliminés. Continuez jusqu'au dernier joueur.",
            "Carrega em Começar e {0} lançam {1}. Carrega em Fechar ronda para a terminar. Os {2} menores lançamentos ficam de fora. Repete até sobrar um jogador.",
            "Нажми «Начать». Затем {0} бросают через {1}. Нажми «Закрыть раунд», чтобы завершить его. Выбывают {2} наименьших результата. Раунды идут до последнего игрока."),
        E("rules_br_closest", "Press Start, and {0} rolls {1}. Press Stop to end the round. The roll closest to {2} wins. Tied players roll again.",
            "Drücke Starten. Dann würfeln {0} mit {1}. Beenden schließt die Runde. Am nächsten an {2} gewinnt. Bei Gleichstand wird erneut gewürfelt.",
            "Pulsa Empezar y {0} tiran {1}. Pulsa Cerrar ronda para terminarla. Gana quien se acerque más a {2}. Los empatados vuelven a tirar.",
            "Appuyez sur Commencer. {0} lancent avec {1}. Appuyez sur Fermer la manche pour la terminer. Le plus proche de {2} gagne. En cas d'égalité, relancez.",
            "Carrega em Começar e {0} lançam {1}. Carrega em Fechar ronda para a terminar. Ganha quem ficar mais perto de {2}. Os empatados lançam outra vez.",
            "Нажми «Начать». Затем {0} бросают через {1}. Нажми «Закрыть раунд», чтобы завершить его. Побеждает ближайший к {2}. При ничьей игроки бросают снова."),
        E("who_party", "everyone in the party", "alle in der Gruppe", "todos los miembros del grupo", "les membres de l'équipe", "todos os membros do grupo", "все в группе"),
        E("who_nearby", "everyone nearby", "alle in der Nähe", "todos los que estén cerca", "les joueurs à proximité", "todos os que estão perto", "все рядом"),
        E("prompt_turn", "{0}, your turn: {1}", "{0}, du bist dran: {1}", "{0}, tu turno: {1}", "{0}, à vous : {1}", "{0}, é a tua vez: {1}", "{0}, твой ход: {1}"),
        E("prompt_coin_call", "{0}, your turn: call heads or tails, then {1}", "{0}, wähle Kopf oder Zahl, dann {1}", "{0}, elige cara o cruz, luego {1}", "{0}, choisissez face ou pile, puis {1}", "{0}, escolhe cara ou coroa, depois {1}", "{0}, выбери орла или решку, затем {1}"),
        E("prompt_coin_roll", "{0}, your turn: you called {1}. Roll {2}", "{0}, dein Tipp war {1}. Würfle {2}", "{0}, elegiste {1}. Tira {2}", "{0}, vous avez choisi {1}. Lancez {2}", "{0}, escolheste {1}. Lança {2}", "{0}, твой выбор: {1}. Брось {2}"),
        E("prompt_hl_first", "{0}, your turn: {1} to set the first number", "{0}, würfle {1} für die erste Zahl", "{0}, tira {1} para fijar el primer número", "{0}, lancez {1} pour fixer le nombre", "{0}, lança {1} para fixar o primeiro número", "{0}, брось {1}, чтобы задать первое число"),
        E("prompt_hl_call", "{0}, your turn: the number is {1}. Call higher or lower, then {2}", "{0}, die Zahl ist {1}. Tippe höher oder tiefer, dann {2}", "{0}, el número es {1}. Elige mayor o menor, luego {2}", "{0}, le nombre est {1}. Choisissez plus ou moins, puis {2}", "{0}, o número é {1}. Escolhe maior ou menor, depois {2}", "{0}, число {1}. Выбери больше или меньше, затем {2}"),
        E("prompt_hl_roll", "{0}, your turn: the number is {1}. You called {2}. Roll {3}", "{0}, die Zahl ist {1}. Dein Tipp war {2}. Würfle {3}", "{0}, el número es {1}. Elegiste {2}. Tira {3}", "{0}, le nombre est {1}. Vous avez choisi {2}. Lancez {3}", "{0}, o número é {1}. Escolheste {2}. Lança {3}", "{0}, число {1}. Твой выбор: {2}. Брось {3}"),
        E("prompt_rr", "{0}, your turn: pull the trigger, {1}", "{0}, du bist dran. Drücke ab mit {1}", "{0}, tu turno. Aprieta el gatillo con {1}", "{0}, à vous. Appuyez avec {1}", "{0}, é a tua vez. Puxa o gatilho com {1}", "{0}, твой ход. Нажми на спуск через {1}"),
        E("prompt_br_wait", "Round {0} starts when the host presses Start.", "Runde {0} beginnt, wenn der Gastgeber Start drückt.", "La ronda {0} empieza cuando el anfitrión pulsa Empezar.", "La manche {0} commence quand l'hôte appuie sur Commencer.", "A ronda {0} começa quando o anfitrião carrega em Começar.", "Раунд {0} начнётся, когда ведущий нажмёт «Начать»."),
        E("prompt_br_closest", "Closest to {0} wins: roll {1} now", "Am nächsten an {0} gewinnt. Würfle jetzt {1}", "Gana el más cercano a {0}. Tira {1} ahora", "Le plus proche de {0} gagne. Lancez {1}", "Ganha o mais próximo de {0}. Lança {1} agora", "Ближайший к {0} победит. Брось {1}"),
        E("prompt_br_tie", "Tie-break, closest to {0}: {1}, roll {2} now", "Stechen, am nächsten an {0}. {1}, würfelt {2}", "Desempate, más cercano a {0}. {1}, tirad {2}", "Égalité, au plus proche de {0}. {1}, lancez {2}", "Desempate, mais próximo de {0}. {1}, lancem {2}", "Ничья. Нужно ближе к {0}. {1}, бросайте {2}"),
        E("prompt_br_first", "Round 1: roll {0} now", "Runde 1. Würfle jetzt {0}", "Ronda 1. Tira {0} ahora", "Manche 1. Lancez {0}", "Ronda 1. Lança {0} agora", "Раунд 1. Брось {0}"),
        E("prompt_br_next", "Round {0}: everyone still in, roll {1} now", "Runde {0}. Wer noch dabei ist, würfelt {1}", "Ronda {0}. Los que siguen dentro tiran {1}", "Manche {0}. Les joueurs encore en jeu lancent {1}", "Ronda {0}. Quem ainda está em jogo lança {1}", "Раунд {0}. Все оставшиеся бросают {1}"),
        E("rolled_count", "{0} rolled so far", "Bisher {0} Würfe", "{0} han tirado", "{0} ont lancé", "{0} já lançaram", "Уже бросили: {0}"),
        E("remaining_rolls", "{0} still in, {1} rolled", "{0} dabei, {1} gewürfelt", "{0} siguen, {1} han tirado", "{0} en jeu, {1} ont lancé", "{0} em jogo, {1} lançaram", "В игре: {0}. Бросили: {1}"),
        E("no_roll", "No roll", "Kein Wurf", "Sin tirada", "Aucun lancer", "Sem lançamento", "Нет броска"),
        E("off_by", "{0} (off by {1})", "{0} (Abstand {1})", "{0} (a {1})", "{0} (écart de {1})", "{0} (a {1})", "{0} (разница {1})"),
        E("wrong_roll", "Wrong roll by {0}. {1}", "Falscher Wurf von {0}. {1}", "Tirada incorrecta de {0}. {1}", "Mauvais lancer de {0}. {1}", "Lançamento errado de {0}. {1}", "Неверный бросок: {0}. {1}"),
        E("reroll", "Roll again with {0}.", "Würfle erneut mit {0}.", "Vuelve a tirar con {0}.", "Relancez avec {0}.", "Lança outra vez com {0}.", "Брось снова через {0}."),
        E("invite_detected", "{0} detected. Do you want to join?", "{0} erkannt. Möchtest du mitspielen?", "Se detectó {0}. ¿Quieres unirte?", "{0} détecté. Voulez-vous rejoindre ?", "{0} detetado. Queres entrar?", "Обнаружена игра «{0}». Присоединиться?"),
    ];

    private static string TranslateArgument(OsAppContext ctx, string key, int index, string value)
    {
        if ((key is "os.venuegames_ui_log_start_one" or "os.venuegames_ui_log_start_many" && index == 0) ||
            (key == "os.venuegames_ui_log_follow" && index == 1))
        {
            var gameKey = value switch
            {
                "Death Roll" => "os.venuegames_game_dr",
                "Coin Flip" => "os.venuegames_game_cf",
                "Higher or Lower" => "os.venuegames_game_hl",
                "Russian Roulette" => "os.venuegames_game_rr",
                "Battle Royale" => "os.venuegames_game_br",
                _ => null,
            };
            return gameKey is null ? value : ctx.Localize(gameKey);
        }
        if ((key is "os.venuegames_ui_rules_rr_first" or "os.venuegames_ui_rules_rr_last" or
            "os.venuegames_ui_rules_rr_rising" or "os.venuegames_ui_bang_number" && index == 0) ||
            (key == "os.venuegames_ui_rr_danger" && index == 1))
        {
            return System.Text.RegularExpressions.Regex.Replace(value, @"^(\d+) to (\d+)$", "$1–$2");
        }
        if (key.StartsWith("os.venuegames_ui_log_roll", System.StringComparison.Ordinal) && index == 1)
        {
            return value.Replace("(entered by hand)", T(ctx, "(entered by hand)"), System.StringComparison.Ordinal);
        }
        if ((key == "os.venuegames_ui_br_eliminated" && index == 1) ||
            (key == "os.venuegames_ui_br_not_closest" && index == 0))
        {
            return value.Replace("(no roll)", T(ctx, "(no roll)"), System.StringComparison.Ordinal);
        }
        var translate = key switch
        {
            "os.venuegames_ui_rules_br_low" or "os.venuegames_ui_rules_br_high" or
            "os.venuegames_ui_rules_br_bottom" or "os.venuegames_ui_rules_br_closest" or
            "os.venuegames_ui_rules_br_highlow" => index == 0,
            "os.venuegames_ui_prompt_coin_roll" or "os.venuegames_ui_wrong_roll" or
            "os.venuegames_ui_log_call" => index == 1,
            "os.venuegames_ui_prompt_hl_roll" => index == 2,
            "os.venuegames_ui_log_roll_verdict" => index == 2,
            "os.venuegames_ui_coin_win" or "os.venuegames_ui_coin_house" or
            "os.venuegames_ui_coin_right" or "os.venuegames_ui_coin_wrong" => index == 0,
            _ => false,
        };
        return translate ? T(ctx, value) : value;
    }
}
