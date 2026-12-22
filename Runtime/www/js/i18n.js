/* Board Game Studio — interface texts (English / Greek) and helpers for game texts. */
(function (G) {
  'use strict';
  const S = {
    en: {
      table: 'Table', tbl_game: 'Game', tbl_felt: 'Felt', tbl_wood: 'Wood', tbl_dark: 'Dark', tbl_blue: 'Blue',
      animations: 'Card animations', on: 'On', off: 'Off',
      upd_new: 'New version {v} — tap to install', upd_hint: 'Open the downloaded file to install the update (allow installs from this source if asked).', upd_check: 'Check for updates', upd_none: 'You have the newest version.', upd_fail: 'Could not check for updates.', upd_off: 'This app does not check for updates.',
      in_this_game: 'In this game:', stats: 'My statistics', st_played: 'Games played', st_won: 'Won', st_lost: 'Lost', st_streak: 'Best winning streak', st_fav: 'Cards you play most', st_none: 'No games finished yet.', st_reset: 'Reset', st_last: 'Last played', st_vs: 'vs computer', st_online: 'with people', old_save: 'The game was updated, so the saved game cannot continue.',
      play_solo: 'Play vs computer', host: 'Host a game', find: 'Find games', rejoin: 'Rejoin game', resume_host: 'Resume hosting', continue_solo: 'Continue vs computer',
      rules: 'Rules', settings: 'Settings', back: 'Back', start: 'Start', leave: 'Leave', ok: 'OK', cancel: 'Cancel', pass: 'Pass', confirm: 'Confirm',
      players: 'Players', bots: 'Computer players', level: 'Level', easy: 'Easy', normal: 'Normal', hard: 'Hard', your_name: 'Your name',
      lobby_name: 'Lobby name', password: 'Password (optional)', internet: 'Internet', wifi: 'Same Wi-Fi', create: 'Create lobby',
      searching: 'Searching for games…', no_games: 'No games found yet. Make sure the host has created a lobby.', join: 'Join', full: 'Full', playing: 'Playing', open: 'Open',
      enter_password: 'Enter the lobby password', wrong_password: 'Wrong password', lobby_full: 'The lobby is full', game_started: 'The game has already started',
      add_bot: 'Add computer', kick: 'Remove', waiting_host: 'Waiting for the host to start…', need_players: 'Need at least {n} players',
      your_turn: 'Your turn', waiting_for: 'Waiting for {who}…', log: 'Log', sheet: 'Score sheet', rulebug: 'This rule is wrong…', rulebug_q: 'What should have happened?', rulebug_ph: 'e.g. The Baron should knock out the player with the LOWER card', rulebug_send: 'Send to the Studio', rulebug_sent: 'Sent to the Studio — it shows on its Home screen.', rulebug_copied: 'Copied — paste it into the Studio: Tell the AI what\'s wrong.', voice: 'Voice', voice_off: 'Off', voice_ptt: 'Push to talk', voice_open: 'Always on', hear: 'Hear others',
      hold: 'HOLD', game_over: 'Game over', winner: 'Winner', winners: 'Winners', no_winner: 'Nobody won', rematch: 'Rematch', you: 'you',
      round: 'Round {n}', turn: 'Turn {n}', music: 'Music', sounds: 'Sounds', language: 'Language', bot_speed: 'Computer speed', slow: 'Slow', fast: 'Fast',
      disconnected: 'Connection lost — reconnecting…', host_left: 'The host closed the game', kicked: 'You were removed from the lobby', connecting: 'Connecting…',
      bot_playing: '(computer plays)', offline: 'offline', leave_resume: 'Leave – resume later', end_game: 'End game for everyone', sure_leave: 'Leave the game?',
      quick_rules: 'Quick rules', rulebook: 'Rulebook', nothing_here: 'Nothing here yet', cards: 'Cards', choose_n: 'Choose {n}', choose_range: 'Choose {a}–{b}',
      revealed: 'Revealed', rolled: 'Rolled', error: 'Rules error', round_win: 'Round winner', you_win: 'You win!', you_lose: 'You lose', volume: 'Volume',
      lobby: 'Lobby', mode: 'Connection', host_label: 'host', seat: 'Seat', empty: 'empty', choose_player: 'Choose a player', choose_card: 'Choose a card', choose: 'Choose',
      wifi_unavailable: 'Wi-Fi games need the Android app', tap_hold_zoom: 'Hold a card to zoom'
    },
    el: {
      table: 'Τραπέζι', tbl_game: 'Παιχνιδιού', tbl_felt: 'Τσόχα', tbl_wood: 'Ξύλο', tbl_dark: 'Σκούρο', tbl_blue: 'Μπλε',
      animations: 'Κίνηση καρτών', on: 'Ναι', off: 'Όχι',
      upd_new: 'Νέα έκδοση {v} — πάτα για εγκατάσταση', upd_hint: 'Άνοιξε το αρχείο που κατέβηκε για να γίνει η ενημέρωση (επίτρεψε την εγκατάσταση αν ζητηθεί).', upd_check: 'Έλεγχος για ενημερώσεις', upd_none: 'Έχεις την πιο νέα έκδοση.', upd_fail: 'Ο έλεγχος για ενημερώσεις απέτυχε.', upd_off: 'Αυτή η εφαρμογή δεν ελέγχει για ενημερώσεις.',
      in_this_game: 'Σε αυτό το παιχνίδι:', stats: 'Τα στατιστικά μου', st_played: 'Παιχνίδια', st_won: 'Νίκες', st_lost: 'Ήττες', st_streak: 'Μεγαλύτερο σερί νικών', st_fav: 'Κάρτες που παίζεις πιο συχνά', st_none: 'Δεν έχει τελειώσει κανένα παιχνίδι ακόμα.', st_reset: 'Μηδενισμός', st_last: 'Τελευταίο παιχνίδι', st_vs: 'με υπολογιστή', st_online: 'με ανθρώπους', old_save: 'Το παιχνίδι ενημερώθηκε, οπότε το αποθηκευμένο παιχνίδι δεν μπορεί να συνεχιστεί.',
      play_solo: 'Παιχνίδι με υπολογιστή', host: 'Φιλοξενία παιχνιδιού', find: 'Εύρεση παιχνιδιών', rejoin: 'Επιστροφή στο παιχνίδι', resume_host: 'Συνέχεια φιλοξενίας', continue_solo: 'Συνέχεια με υπολογιστή',
      rules: 'Κανόνες', settings: 'Ρυθμίσεις', back: 'Πίσω', start: 'Έναρξη', leave: 'Αποχώρηση', ok: 'OK', cancel: 'Άκυρο', pass: 'Πάσο', confirm: 'Επιβεβαίωση',
      players: 'Παίκτες', bots: 'Παίκτες υπολογιστή', level: 'Επίπεδο', easy: 'Εύκολο', normal: 'Κανονικό', hard: 'Δύσκολο', your_name: 'Το όνομά σου',
      lobby_name: 'Όνομα λόμπι', password: 'Κωδικός (προαιρετικός)', internet: 'Ίντερνετ', wifi: 'Ίδιο Wi-Fi', create: 'Δημιουργία λόμπι',
      searching: 'Αναζήτηση παιχνιδιών…', no_games: 'Δεν βρέθηκαν παιχνίδια. Βεβαιώσου ότι ο οικοδεσπότης έφτιαξε λόμπι.', join: 'Μπες', full: 'Γεμάτο', playing: 'Σε εξέλιξη', open: 'Ανοιχτό',
      enter_password: 'Δώσε τον κωδικό του λόμπι', wrong_password: 'Λάθος κωδικός', lobby_full: 'Το λόμπι είναι γεμάτο', game_started: 'Το παιχνίδι έχει ήδη ξεκινήσει',
      add_bot: 'Προσθήκη υπολογιστή', kick: 'Αφαίρεση', waiting_host: 'Αναμονή για έναρξη από τον οικοδεσπότη…', need_players: 'Χρειάζονται τουλάχιστον {n} παίκτες',
      your_turn: 'Η σειρά σου', waiting_for: 'Αναμονή για {who}…', log: 'Ιστορικό', sheet: 'Φύλλο πόντων', rulebug: 'Λάθος κανόνας…', rulebug_q: 'Τι έπρεπε να γίνει;', rulebug_ph: 'π.χ. Ο Βαρόνος πρέπει να βγάζει τον παίκτη με τη ΜΙΚΡΟΤΕΡΗ κάρτα', rulebug_send: 'Στείλε στο Studio', rulebug_sent: 'Στάλθηκε στο Studio — φαίνεται στην αρχική του οθόνη.', rulebug_copied: 'Αντιγράφηκε — επικόλλησέ το στο Studio: Πες στο AI τι φταίει.', voice: 'Φωνή', voice_off: 'Κλειστή', voice_ptt: 'Πάτα για ομιλία', voice_open: 'Πάντα ανοιχτή', hear: 'Άκου τους άλλους',
      hold: 'ΚΡΑΤΑ', game_over: 'Τέλος παιχνιδιού', winner: 'Νικητής', winners: 'Νικητές', no_winner: 'Κανείς δεν κέρδισε', rematch: 'Ρεβάνς', you: 'εσύ',
      round: 'Γύρος {n}', turn: 'Σειρά {n}', music: 'Μουσική', sounds: 'Ήχοι', language: 'Γλώσσα', bot_speed: 'Ταχύτητα υπολογιστή', slow: 'Αργά', fast: 'Γρήγορα',
      disconnected: 'Χάθηκε η σύνδεση — επανασύνδεση…', host_left: 'Ο οικοδεσπότης έκλεισε το παιχνίδι', kicked: 'Αφαιρέθηκες από το λόμπι', connecting: 'Σύνδεση…',
      bot_playing: '(παίζει ο υπολογιστής)', offline: 'εκτός', leave_resume: 'Έξοδος – συνέχεια αργότερα', end_game: 'Τέλος για όλους', sure_leave: 'Αποχώρηση από το παιχνίδι;',
      quick_rules: 'Σύντομοι κανόνες', rulebook: 'Εγχειρίδιο', nothing_here: 'Τίποτα ακόμα', cards: 'Κάρτες', choose_n: 'Διάλεξε {n}', choose_range: 'Διάλεξε {a}–{b}',
      revealed: 'Αποκάλυψη', rolled: 'Ζαριά', error: 'Σφάλμα κανόνων', round_win: 'Νικητής γύρου', you_win: 'Κέρδισες!', you_lose: 'Έχασες', volume: 'Ένταση',
      lobby: 'Λόμπι', mode: 'Σύνδεση', host_label: 'οικοδεσπότης', seat: 'Θέση', empty: 'κενή', choose_player: 'Διάλεξε παίκτη', choose_card: 'Διάλεξε κάρτα', choose: 'Διάλεξε',
      wifi_unavailable: 'Τα παιχνίδια Wi-Fi χρειάζονται την εφαρμογή Android', tap_hold_zoom: 'Κράτα πατημένη μια κάρτα για μεγέθυνση'
    }
  };
  const I = {
    lang: 'en', langs: ['en', 'el'],
    init(def) {
      const saved = (() => { try { return localStorage.getItem('bgs_lang'); } catch (e) { return null; } })();
      if (def && def.languages) I.langs = def.languages;
      const phone = (navigator.language || 'en').slice(0, 2);
      I.lang = saved || (I.langs.includes(phone) ? phone : I.langs[0] || 'en');
      if (!S[I.lang]) S[I.lang] = S.en;
    },
    set(l) { I.lang = l; try { localStorage.setItem('bgs_lang', l); } catch (e) { } },
    T(k, args) { let s = (S[I.lang] && S[I.lang][k]) || S.en[k] || k; if (args) for (const a in args) s = s.split('{' + a + '}').join(args[a]); return s; },
    tx(t) { if (t == null) return ''; if (typeof t === 'string' || typeof t === 'number') return String(t); return t[I.lang] || t.en || Object.values(t)[0] || ''; },
    add(lang, table) { S[lang] = Object.assign({}, S.en, S[lang] || {}, table); }
  };
  G.I18N = I;
  G.T = I.T; G.tx = I.tx;
})(window);
