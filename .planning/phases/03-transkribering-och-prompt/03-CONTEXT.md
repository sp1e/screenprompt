# Fas 3: transkribering och prompt

Användaren bad 2026-10-17 att fortsätta enligt kravbilden med lokal transkribering efter stopp, ett separat redigerbart promptförslag och manuellt valda markerade skärmbilder. CPU och RAM ska förbli låga. Fas 2:s handprov är fortsatt öppna och ska inte förvandlas till godkännanden i denna fas.

## Beslut från kravbilden

- Windows Forms fortsätter vara huvudprogrammet. Lokal efterstopp-transkribering är standard. Ingen AI-modell eller transkriberingsmotor hålls laddad i tray-vila.
- Svenska och engelska ska fungera utan automatisk översättning av originalet; blandat språk får redovisade kvalitetsgränser och handprov.
- Originaltranskriptet visas separat och skrivs inte över när användaren ändrar promptförslaget. Prompten och bildurvalet granskas före kopiering. Ingen automatisk sändning eller styrning av Claude/Codex.
- Transkriberingskällorna väljs oberoende av videoexportens ljudmix, utifrån mikrofon-/datorljudsvalen från fas 2. Den faktiska använda ljudkällan visas. En saknad sidofil får inte tyst ge mer ljud än användaren valt.
- Text och valda utplattade bilder är AI-underlaget. Videon fortsätter redigeras och kopieras separat. Urklippsfiler ska överleva stängd granskning/avslutad app.
- Valbar live-transkribering och extern tjänst ingår som aktiva tillval i kravbilden. De får inte vara standard eller tyst reserv vid lokalt fel. Om tillval saknar verifierad implementation ska fasstatus och STT-01 hållas öppna för dem.
- Projekt sparas endast på begäran. Transkript, separat prompt och bildurval ska kunna följa med ett portabelt projekt; äldre 0.2-projekt ska fortfarande kunna öppnas.

## Prestanda och verifiering

Undersök en liten flerspråkig whisper.cpp-modell och separat begränsad CPU-process. Lås versioner, SHA-256 och licenser för motor/modell; inga modellvikter eller personligt material får hamna i git. En första modellinstallation ska ha begriplig storleks-/nätverksstatus, avbryt och integritetskontroll. Själva lokala transkriberingen får inte skicka ljud eller kräva nätverk.

Automatiska röstprov använder lokalt syntetiserat testtal och tystnad, aldrig användarmikrofon eller generell loopback. Prova verklig motor, svenska/engelska där lokalt testtal finns, källval, tystnad, avbrott, processfrigöring, oförändrat originaltranskript, promptredigering, portabel projektrundresa och beständigt urklipp. Håll gränsen mot fysisk acceptans.

Mät aktiv transkribering separat med modell, trådar, ljudlängd, CPU och Working Set/Private Bytes. Mät hela egna processträdets vila före och efter flera jobb: minst 15 sekunders uppvärmning och 60 mätpunkter, CPU under 0,5 procent och både Working Set/Private Bytes under 100 000 000 byte. Ingen tvingad GC eller minnestrimning.

Bygg 0.3 till en ny kandidatplats. Den verifierade 0.2-installationen ska förbli användbar under arbetet. Uppdatering sker först efter tekniska kontroller; föregående version bevaras. Inga förändringar i det äldre sp1e-projektet.
