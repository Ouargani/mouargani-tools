# Mouargani Tools

Un tableau de bord Windows pour préparer une session Valorant ou Counter-Strike, observer le PC et comparer les résultats.

**[Télécharger MouarganiTools.exe](dist/MouarganiTools.exe)** · [Présentation](https://ouargani.github.io/mouargani-tools/) · Licence MIT

## L'expérience

- Interface sombre cyan/violet, transitions au survol et apparition progressive.
- Cartes avant/après pour les FPS relevés dans le jeu et le ping ICMP mesuré automatiquement.
- Courbe de ping réel, CPU, mémoire et trafic réseau.
- Profils Valorant et CS2/CS:GO : alimentation Haute performance si disponible et priorité du jeu Au-dessus de la normale.
- Retour aux réglages précédents à l'arrêt du boost ou à la fermeture normale.
- Nettoyage des fichiers temporaires du compte de plus de 7 jours, avec aperçu et confirmation.

## Utilisation

Sur Windows 11, ouvre `MouarganiTools.exe`, choisis ton jeu puis lance-le. L'application reste ouverte pendant la session. Les mesures ICMP avant/après sont automatiques. Pour comparer les FPS et le ping du serveur, relève les valeurs dans le jeu dans la même scène et saisis-les dans les champs prévus. Une valeur absente reste affichée comme absente.

Le rapport est enregistré dans `%LOCALAPPDATA%\Mouargani Tools\rapport.txt`. L'application ne demande pas de compte. Le fichier est non signé ; aucune signature d'éditeur commercial n'est revendiquée.

## Ce que les mesures signifient

Le ping ICMP par défaut cible `1.1.1.1`, pas le serveur de jeu. Cette application n'a pas de relais VPN et ne peut pas corriger à elle seule le routage du fournisseur d'accès. La priorité CPU et le profil d'alimentation ne garantissent pas de gain. Les FPS ne sont pas capturés automatiquement : ils sont saisis par l'utilisateur. Un test court n'établit pas un gain durable.

Le nettoyage libère de l'espace ; il ne garantit pas une hausse des FPS. Il conserve les fichiers récents, ignore les liens symboliques et les fichiers verrouillés. Les navigateurs, téléchargements, jeux et protections Windows ne sont pas modifiés.

## Compiler depuis les sources

Prérequis : Windows avec .NET Framework 4.8 et son compilateur C#.

```powershell
powershell -NoProfile -File .\build.ps1
```

Le script compile, exécute les tests de statistiques et de nettoyage dans un dossier temporaire de test, génère l'icône et produit `dist/MouarganiTools.exe`. Aucune bibliothèque externe n'est nécessaire.

Les animations sont suspendues lorsque la fenêtre est minimisée ou inactive. Le programme reste un outil local expérimental : teste les changements dans tes conditions de jeu et utilise « Terminer la session » pour les annuler.

## Contribuer

Les corrections, améliorations d'accessibilité et mesures reproductibles sont bienvenues. Pour un bug, indique la version de Windows, le comportement attendu et les étapes pour le reproduire. Ne publie pas de mots de passe ou de journaux privés.

---

Créé pour la communauté par **Mouargani**. Contact Discord : **mouargani**.
