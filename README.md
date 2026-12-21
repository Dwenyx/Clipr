# Clipr – enregistreur de clips léger pour Windows

Clipr garde en permanence les **30 dernières secondes** de ton écran (avec le son du PC).
Quand il se passe un truc cool, appuie sur **Alt + F10** : le clip est sauvegardé en MP4 dans `Vidéos\Clipr`.
Pour filmer librement, appuie sur **Alt + F9** pour démarrer, puis encore une fois pour arrêter.
Pour une capture d'écran (PNG), appuie sur **Alt + F8**.

## Installation

1. Télécharge **`Clipr-Setup.exe`** et lance-le. Tout est dedans (l'app et son moteur vidéo) : rien d'autre à télécharger.
   Windows peut afficher « Windows a protégé votre ordinateur » (l'app n'est pas encore signée) : clique **Informations complémentaires**, puis **Exécuter quand même**.
2. Le logo s'anime au centre de l'écran, puis l'installateur s'ouvre : choisis tes options et clique **Installer**.
   Pas besoin des droits administrateur : Clipr s'installe dans `%LOCALAPPDATA%\Programs\Clipr`.
3. Clique **Lancer Clipr**. Tu peux ensuite supprimer `Clipr-Setup.exe`.

Pour mettre à jour : lance la nouvelle version de `Clipr-Setup.exe`, elle remplace l'ancienne.
Pour désinstaller : Paramètres Windows → Applications → Clipr → Désinstaller (ou À propos → Désinstaller dans l'app). Tes clips sont conservés.

## L'app

- **Accueil** : trois grandes tuiles à cliquer, Clip (durée réglable dans le coin), Enregistrer / Arrêter (chrono) et Capture d'écran, chacune avec son raccourci. Derniers clips en dessous.
- **Captures** : page à part pour les captures d'écran (PNG, rangées dans Vidéos\Clipr\Captures), avec leurs propres dossiers.
- **Mes clips** : galerie des vidéos. Les dossiers sont des tuiles comme les vidéos : glisse une vidéo sur un dossier pour la ranger, sur une autre vidéo pour créer un dossier avec les deux, un dossier sur un autre pour l'y mettre, ou sur « Retour » pour sortir. Une confirmation est demandée avant toute suppression (corbeille Windows).
- **Paramètres** : couleur d'accent (rouge par défaut, 9 choix), 6 fonds teintés (Noir, Graphite, Minuit, Prune, Forêt, Bordeaux) qui changent en direct, animations on/off, durée du clip, 30/60/120/144 im/s, qualité avec débit et taille estimée, écran, audio (son du PC et micro : choix du périphérique, volume et barre de niveau en direct), trois raccourcis, emplacement des vidéos, sons (volume ; uniquement pour un clip, une capture, le début / la fin d'un enregistrement, la pause et la reprise), notification à l'écran, lancement avec Windows. Tout s'applique tout de suite.
- **Rangé par jeu** : un clip, une capture ou un enregistrement fait en jeu va dans un dossier au nom du jeu, créé avec son logo (option dans Paramètres).
- **Éditeur** : dans l'aperçu, « Couper » garde seulement le passage choisi ; « Vertical » fait une version 9:16 (recadrée ou image entière sur fond flou) pour TikTok, Shorts et Reels. L'original est gardé.
- **Pistes séparées** : avec le micro, la vidéo a trois pistes audio : le mélange, le jeu seul et le micro seul.
- **Français et anglais** (Paramètres > Langue, automatique par défaut).
- **Signaler un problème** (À propos) : un zip avec le journal et les infos du PC est créé sur le bureau, et la page GitHub pour l'envoyer s'ouvre.
- Fermer la fenêtre ne coupe pas Clipr : il continue près de l'horloge (clic sur l'icône pour rouvrir, clic droit pour le menu).
- Quand un clip est sauvé en jeu, une petite carte apparaît en bas à droite avec un son (désactivables).

## Enregistrement libre

L'enregistrement libre ne lance pas de deuxième capture : Clipr met simplement de côté les morceaux de 2 s déjà encodés au fur et à mesure, puis les assemble quand tu arrêtes. Ça ne coûte donc presque rien de plus. Le début peut inclure jusqu'à 2 s avant l'appui.

## Pourquoi c'est léger

- **Capture et encodage sur la carte graphique** (NVIDIA NVENC, AMD AMF ou Intel Quick Sync) : le processeur ne travaille presque pas. Sur les PC à deux puces graphiques (portables) ou à plusieurs écrans, Clipr filme sur la carte à laquelle l'écran est branché ; si la capture GPU ne marche pas, il se rabat sur une copie d'écran classique.
- **Pas de ré-encodage à la sauvegarde** : le clip est assemblé à partir de morceaux de 2 s déjà prêts.
- **Espace disque fixe** : le tampon tourne en boucle (environ 70 Mo pour 30 s en qualité moyenne).
- **Fenêtre fermée = interface libérée** : en arrière-plan il ne reste que la capture, les animations ne tournent que quand la fenêtre est ouverte.

## Limites connues

- Le son capturé est celui de la sortie audio par défaut au démarrage. Si tu changes de casque, fais Pause puis Reprendre.
- L'app n'est pas signée : Windows peut afficher « Windows a protégé votre ordinateur ». Clique sur « Informations complémentaires » puis « Exécuter quand même ».
- Le plein écran « exclusif » peut couper la capture un instant (Clipr la relance seul). Le mode « fenêtré sans bordure » marche le mieux et permet d'afficher la notification.
- Journal en cas de souci : `%LOCALAPPDATA%\Clipr\log.txt` (bouton dans À propos).

## Crédits

- Sons : « Interface Sounds » et « UI Audio » de Kenney (kenney.nl), licence CC0 (domaine public). Les licences sont dans `source/Assets/Sounds/`.
- Logo : original, fait pour Clipr (`Clipr-logo.png`).
- Capture et encodage : FFmpeg. Audio : NAudio.

## Code source

Dossier `source/` : C# / .NET 8 WPF + NAudio (son) + ffmpeg (capture et encodage).
Compiler l'installateur : `FFMPEG_EXE=chemin/vers/ffmpeg.exe ./build.sh` (produit `dist/Clipr-Setup.exe`).

## Licence

© 2026 Dwenyx. Tous droits réservés : voir [LICENSE](LICENSE). Composants tiers (FFmpeg, NAudio, sons) : voir [THIRD-PARTY-NOTICES.txt](THIRD-PARTY-NOTICES.txt).
