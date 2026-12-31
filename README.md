# FlashLAN | فلاش لان
Instant Offline LAN. Zero Setup. / شبكة محلية فورية… بدون إنترنت أو إعدادات.

Build: `dotnet test tests` then `dotnet publish src -c Release -r win-x64 --self-contained -p:PublishSingleFile=true`
البناء: نفس الأمرين أعلاه على ويندوز مع .NET 8 SDK.

- 1 device: takes 192.168.50.1 (set the other device's IP manually). جهاز واحد: يأخذ العنوان .1 وتضبط الآخر يدوياً.
- 2 devices: choose P2P on both, select the peer. جهازان: اختر P2P على الاثنين.
- 3+: one hosts, others join with its IP. ثلاثة أو أكثر: واحد يستضيف والبقية ينضمون بعنوانه.
- Verify: each pilot appears in FlightGear's multiplayer pilot list. التحقق: يظهر كل طيار في قائمة اللاعبين داخل FlightGear.

Not yet: secondary tools tab, dark theme, DHCP server, ARP check, COM firewall API, MVVM.
لم يُنفذ بعد: تبويب الأدوات، الوضع الداكن، خادم DHCP، فحص ARP، واجهة COM للجدار الناري، نمط MVVM.
