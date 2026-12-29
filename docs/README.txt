Korvi 1.3.1  |  Windows x64
English / العربية / Français (LIS-MOI.txt)

BEFORE YOU START

Use only files you have permission to download. Auto-start torrents is on
by default in Korvi Manager for eligible DODI and Online-Fix articles.
Peers can see your IP address and receive data. Turn this off in the
extension's Settings before adding a page if you want to review it.
Hashes cannot prove a file is safe. Leave blocked files in quarantine.

Upgrading from 1.3? Pause transfers and exit Manager from the tray.
Run the 1.3.1 installer, reload Korvi and refresh open browser tabs.
Keep your current folders and partial downloads in place.

For a DataNodes batch, paste one page per line into the extension using
https://datanodes.to/id/name.zip. Check the selection and choose Start in
Korvi Manager. Keep the tab open and complete any site checks. The
DataNodes only mode excludes other hosts. Keep batches small enough
to finish checking links within 15 minutes.

Published version 1.3.1 and download verification
https://github.com/MIMOMODE/korvi/releases/tag/v1.3.1
https://github.com/MIMOMODE/korvi/blob/v1.3.1/docs/RELEASE-1.3.1.md
Illustrated guide
https://github.com/MIMOMODE/korvi/blob/v1.3.1/docs/GUIDE.md

ADD LINKS AND MEDIA

Keep your usual game settings. For other files, open Import links (Ctrl+I)
in Manager. Paste one HTTPS link per line or import a UTF-8 TXT list.
Use Check headers to look up missing names and sizes. Correct flagged
rows before adding the batch. Set folders sets a destination per category.

Stay online during setup. Korvi downloads, verifies and configures
FFmpeg, FFprobe, yt-dlp and a private copy of Node.js for your Windows
account. It leaves the system PATH unchanged. Keep the tools in
%LOCALAPPDATA%\Korvi\tools. If a download fails, check the connection
and disk space, then click Retry tools in Korvi Setup.

Load the extension in your browser. In Settings > Browser, enable
Only on this site or MP4 & MP3 on all HTTPS sites. Grant site access,
start playback and choose MP4 for video or MP3 for audio. Live,
protected and sign-in-only media are unsupported.

For a public YouTube video, Manager requests fresh links once after HTTP
403 or 410. For a row that failed before updating, check for a duplicate
in the queue before you click Retry.

In the extension's Settings > Browser, enable
the context menu, media scan or browser handoff separately. Authorize
each site before handing off its ordinary downloads to Manager. If the
handoff is uncertain, check both queues before trying again.

Press Ctrl+M to open Media. For unprotected HLS/DASH videos on demand,
open Video link, paste a .m3u8 or .mpd link, click Inspect, select the
quality and tracks, then click Queue video. For a local file, choose
Audio tools > Open media, select a track and format, then Export audio.
Original copies the audio without re-encoding.

To use your own programs, open Media > YouTube tools or change only
FFmpeg and FFprobe in Media > Audio tools > Choose tools.

Choose Balanced, Full speed or Gaming on the desktop. Gaming starts one
new stream at a time and defaults to 1 MiB/s. Adjust this in Settings.
The close prompt can remember your choice. Reset it in Settings under
When closing the window. Use the folder icon beside each file to open
the game folder. Existing transfers keep their original paths.

INSTALL OR UPDATE

1. Download the Windows installer. The first setup downloads about 181 MB
   of additional tools. Allow at least 400 MiB free on your Windows drive.
   https://github.com/MIMOMODE/korvi/releases/download/v1.3.1/Korvi-Manager-v1.3.1-setup.exe
   Verify GitHub downloads on the release page. If upgrading, pause
   transfers and exit Manager from the tray. Keep AppData and your partial
   files in place. Run Korvi-Manager-v1.3.1-setup.exe.
2. Choose Chrome, Opera, Firefox, Brave or Zen from the Browser dropdown.
   For Opera GX, choose Opera. Click Install and open. Wait for setup
   to finish, then click Copy path.
3. Chrome, Opera and Brave open Extensions automatically. If needed, enter
   chrome://extensions/, opera://extensions/ or brave://extensions/.
   Enable Developer mode, click Load unpacked and select the copied folder.
   %LOCALAPPDATA%\Korvi\extension
   For Firefox or Zen, open about:debugging#/runtime/this-firefox.
   Click Load Temporary Add-on, paste the path to manifest.json and click
   Open. Repeat this step each time you restart Firefox or Zen.
   %LOCALAPPDATA%\Korvi\firefox\manifest.json
4. If the extension is already loaded from this folder, reload it on
   the extensions page. Refresh open tabs and choose Settings >
   Open Korvi Manager to test the connection. The manager starts on demand.

Open Start > Korvi > Korvi Manager for everyday use. To restore the
temporary extension, choose Reload Korvi in Zen or Reload Korvi in Firefox
and use Copy path. If the shortcuts are missing in an earlier build, load
the saved manifest above. Keep AppData and your downloads in place.

Choose Settings > Downloads for file selection and Settings > Display and
alerts for popup preferences. Manager groups failures by batch. Open
Attention and double-click a file for details. Choose Diagnostics to
preview a report without links, paths or file names. Only Copy report
copies it to the clipboard. Nothing is sent automatically.
Check Settings > Schedule for queued downloads and App behavior to mute
desktop notifications.

Run Korvi Setup to add another browser. To use JDownloader, choose it in
the extension’s Settings and open JDownloader on this PC.

Paste one article in Extract, click the button on a supported game page
or enter up to 40 articles in Queue, one per line. Queued pages use your
saved preferences.

On a FitGirl page with separate packs, keep Game selected. Clear
Languages and Options, expand Languages and choose the packs you want.
Check DLC separately if available. Links only checks the selected files.
Start in Korvi Manager sends the batch once all its links are ready.
Keep the browser open for matching FileKeeper and DataNodes links.
FileKeeper may have a separate countdown for every file.

A batch appears as one row in Korvi Manager. Click its arrow to see each
file. Drag from empty space to select several rows. Hold Ctrl while
dragging to add to the selection. If the extension says Send unconfirmed,
check the manager queue before sending again.

With Korvi Manager, Auto-start torrents is on by default for new DODI
and Online-Fix articles. One matching torrent or magnet starts after
validation. You can turn it off to wait for Start in Korvi Manager. Archive
batches use the separate Auto-start selected files setting.
For the DayZavr type of Online-Fix link, update the extension and the
Windows manager together. The app waits for the countdown and checks the
single torrent in a public MEGA folder. The first volume can be an EXE.
The manager never runs it. A matching file name cannot establish safety.
For DODI, keep the Zovo countdown window visible. Auto-start prefers a
torrent. If the direct link is unavailable, Auto-start can search
Torrents CSV by title and DODI label. The manager verifies the hash, name
and size using metadata from iTorrents or peers. If there is no unique
match and the host requires verification, open the matching torrent
page, complete the check and keep it open. Auto-start can pick up a
released link for the current job. Retry rechecks known host pages.
The catalog needs a unique match and a host filename or matching DODI
share heading. For selective releases, the manager verifies the minimum
size and listed optional files before starting the complete torrent.
The queue omits separate patch versions. Online-Fix compares the listed
game version or build with versioned torrent filenames. On NTFS, large
new Online-Fix archives use sparse partial files until more pieces arrive.
For a failed FileKeeper torrent, select Retry on the same row. The
manager handles the free countdown. If the row is waiting in Review,
extract the same article again. A match reuses the row and folder.
Matching metadata cannot guarantee the exact build or bundled DLC.
Allow the new host and redirect permissions when reloading the extension.
For an attachment choose Open and collect torrent, allow your browser’s
downloads permission and complete any host verification. Leave the file
in your Windows profile's Downloads folder with its original name. The
manager can collect it automatically for 15 minutes. For other folders
use Open torrent. Sign-in, CAPTCHAs or ambiguous links can prevent
a transfer. Peers can see your
IP address and may receive data. Manual imports still need review.

In Korvi Setup, click Choose beside Folder for new downloads. Existing
downloads keep their locations. Audio goes to Music and video to Videos
unless you choose other folders in Import links > Set folders.

Open a file's … menu and choose Connections to inspect active HTTPS
transfers. If a torrent is blocked, check Manager for the name and type
of the file that triggered the warning.

The default folder is Downloads\Korvi. Under Settings > Download location,
click Choose, pick a writable folder and click Save settings. Default
restores the original folder. Existing jobs keep their paths. New HTTP
files up to 24 MiB use one connection and hash while downloading.
Larger transfers use up to the configured limit when ranges are available.
Choose Full speed before starting a new large HTTP download to write
parallel ranges into one temporary file. Verification overlaps the
download. Existing partial files keep their original layout.
Full speed allows up to 16 HTTP streams per file, 160 peers per
torrent and 256 peers total. Slow public Online-Fix torrents can use
a matching Pixeldrain mirror. The manager verifies each torrent piece.

Under Settings, enable Extract Online-Fix games and apply Fix Repair
to unpack completed games automatically. This separate option starts
off. Encrypted multipart RARs need WinRAR in Program Files. The password
is supplied automatically. A matching repair can replace files only in
the new Game folder. Existing games and downloaded archives are kept.
Nothing from the archive is launched. The manager compares each repair
file with its SHA-256 digest before publishing the Game folder. If a
file is missing, blocked or changed, check Attention and Windows Security.
Leave quarantined files in quarantine. The retry action stays disabled
for a failed repair check. For other extraction errors, fix the cause
first, then choose Retry extraction from the row menu.

Use the tray menu to exit. Open desktop Settings
to change parallel jobs, connections per file, bandwidth, notifications,
automatic extraction and launch at Windows sign-in. Daily hours are local.
Equal start and end hours allow downloads all day. Cancel keeps partial
files for Retry. Remove from list keeps files on disk.
Delete files permanently deletes downloaded and partial files. Extracted
copies stay on disk. To delete files, select the rows, press Delete and
confirm Delete files. This also works during a transfer.
Your queue, settings and cached metadata are in %LOCALAPPDATA%\Korvi\data.
Windows encrypts the saved transfer queue for your account.

Use Open torrent for a local .torrent file. Select Review torrent in the
app. Magnet links require peer contact to fetch
metadata. Peers can see your IP and data may be uploaded during transfer.
Compare the name, file list, sizes and info hash with a trusted source.
SHA-256 is compared when an expected digest is provided. A correct hash
cannot prove that a download is safe. Scan files before use. Nothing is
executed automatically. Use only files you are authorized to download.

For JDownloader select it under Settings and open JDownloader 2 locally.
Connect a MyJDownloader device to see real progress. Local Click'n'Load
can confirm receipt only. The browser updater offers signed stable
extension releases. Install manager upgrades manually after exiting it.

To unregister the manager, exit it and run in PowerShell
& "$env:LOCALAPPDATA\Korvi\bin\Korvi.Manager.exe" --unregister
Remove the extension in your browser. This preserves files and settings.

العربية  |  Korvi 1.3.1

تظل إعدادات الألعاب كما هي. اضغط Ctrl+I للصق روابط HTTPS أو استيراد
ملف TXT. ضع رابطًا واحدًا في كل سطر. اختر Set folders لتعيين مجلد لكل فئة.
افتح Details ثم Diagnostics لمعاينة تقرير خالٍ من الروابط والأسماء والمسارات.
اضغط Copy report لنسخ التقرير إلى الحافظة. لا يُرسل التقرير تلقائيًا.

أبقِ اتصال الإنترنت نشطًا أثناء التثبيت. حجم تنزيل الأدوات أول مرة نحو 181 ميغابايت.
ينزّل Korvi أدوات FFmpeg وFFprobe وyt-dlp ونسخة خاصة من Node.js،
ويتحقّق منها ويضبطها تلقائيًا لحسابك دون تغيير متغيّر PATH للنظام.
اترك الأدوات في المجلد التالي
%LOCALAPPDATA%\Korvi\tools
إذا تعذّر التنزيل، تحقّق من اتصالك والمساحة المتاحة ثم اضغط Retry tools
في Korvi Setup لإعادة المحاولة دون إعادة تثبيت المدير.

بعد تحميل الإضافة في المتصفح، افتح إعدادات الإضافة ثم المتصفح.
اسمح بالوصول إلى الموقع الحالي أو جميع مواقع HTTPS. شغّل الفيديو
واختر MP4 للفيديو أو MP3 للصوت. لا يمكن تنزيل البث المباشر أو المحتوى
المحمي أو الذي يتطلب تسجيل الدخول.

عند الخطأ 403 أو 410 يطلب المدير روابط جديدة لفيديو YouTube العام مرة واحدة.
إذا فشل التنزيل قبل التحديث، تأكد من عدم تكراره في قائمة الانتظار ثم اضغط Retry.

من خيارات المتصفح في إعدادات الإضافة يمكنك تفعيل قائمة
النقر بالزر الأيمن أو البحث عن الوسائط في التبويب الحالي أو نقل التنزيلات
كلًّا على حدة. أضف المواقع المسموح بها قبل نقل التنزيلات العادية.

اضغط Ctrl+M لفتح Media. لفيديوهات HLS وDASH غير المحمية عند الطلب،
اختر Video link والصق رابط القائمة ثم اضغط Inspect واختر الجودة
والمسارات المطلوبة ثم Queue video. لاستخراج الصوت من ملف محلي اختر
Audio tools ثم Open media وحدد المسار والصيغة ثم اضغط Export audio.
يحافظ خيار Original على المسار دون إعادة ترميز.
لاستخدام أدواتك الخاصة افتح Media ثم YouTube tools. لتغيير FFmpeg
وFFprobe فقط، اختر Audio tools ثم Choose tools.

استخدم ملفات يحق لك تنزيلها فقط. يبدأ تنزيل التورنت تلقائيًا للصفحات
المتوافقة من DODI وOnline-Fix. قد يرى الأقران عنوان IP الخاص بك
ويتلقون أجزاء من الملفات. عطّل هذا الخيار من إعدادات الإضافة قبل إضافة
الصفحة إذا أردت مراجعتها. اترك الملفات المحظورة في الحجر الصحي.

اختر الوضع المتوازن أو السرعة الكاملة أو وضع اللعب من تطبيق ويندوز.
يخفض وضع اللعب الأولوية ويحدّ السرعة ويؤجل فك الضغط. يمكنك تعديل
الحد وتغيير سلوك إغلاق النافذة من الإعدادات. لكل لعبة جديدة مجلد باسمها.

للترقية من الإصدار 1.3، استخدم برنامج التثبيت 1.3.1 لتحديث المدير والإضافة معًا.
لتنزيل ملفات من DataNodes فقط، ألصق رابط كل ملف في سطر منفصل مع اسم الملف
في نهاية الرابط. اختر الملفات وابدأ التنزيل في مدير Korvi. أبقِ التبويب مفتوحًا
وأكمل أي تحقق يطلبه الموقع. اختر مجموعات صغيرة لأن مهلة المتابعة 15 دقيقة.
نزّل برنامج التثبيت من GitHub وتحقق من التوقيع في صفحة الإصدار.
https://github.com/MIMOMODE/korvi/releases/tag/v1.3.1
https://github.com/MIMOMODE/korvi/releases/download/v1.3.1/Korvi-Manager-v1.3.1-setup.exe
للتحديث، أوقف التنزيلات مؤقتًا وأغلق المدير من منطقة الإعلام. احتفظ بمجلد
AppData والملفات الجزئية وشغّل برنامج التثبيت. بعد التحديث أعد تحميل الإضافة.
من قائمة Browser اختر Chrome أو Opera أو Firefox أو Brave أو Zen، ثم
اضغط Install and open وانتظر اكتمال التثبيت ثم اضغط Copy path لنسخ المسار.
اختر Opera لمتصفح Opera GX.
تُفتح صفحة الإضافات تلقائيًا في كروم وأوبرا وبريف. إذا لم تفتح، اكتب
chrome://extensions/ أو opera://extensions/ أو brave://extensions/ في شريط العنوان.
فعّل وضع المطوّر، واختر تحميل إضافة غير مضغوطة والصق مسار المجلد ثم أكّد الاختيار.
%LOCALAPPDATA%\Korvi\extension
في فايرفوكس أو Zen افتح about:debugging#/runtime/this-firefox واختر تحميل إضافة
مؤقتة. الصق مسار الملف واضغط فتح. الإضافة غير موقّعة من موزيلا، لذا أعد
هذه الخطوة بعد كل إعادة تشغيل للمتصفح.
من قائمة ابدأ اختر Korvi Manager لإدارة التنزيلات أو Korvi Setup لإضافة متصفح.
اختر Reload Korvi in Zen أو Reload Korvi in Firefox لإعادة تحميل الإضافة.
يمكنك أيضًا فتح الملف التالي مباشرة من نافذة اختيار الإضافة المؤقتة.
احتفظ بمجلد AppData وبملفاتك. لا تحتاج إلى إعادة التثبيت.
%LOCALAPPDATA%\Korvi\firefox\manifest.json
احتفظ بالملفات في مكانها وشغّل برنامج التثبيت مجددًا لإضافة متصفح آخر.

اختر مدير التنزيل من الإعدادات. عند إرسال الملفات يبدأ تطبيق ويندوز
تلقائيًا. اختر لغات اللعبة والملفات الاختيارية. يمكنك تفعيل الإرسال
التلقائي للاختيارات المكتملة. استخدم زر الصفحة أو ألصق رابط المقالة
أو أضف حتى 40 رابطًا في الطابور، رابطًا في كل سطر. اترك المتصفح مفتوحًا
لتجديد الروابط المدعومة. قد تتطلب بعض الصفحات تسجيل الدخول أو مراجعة
روابط وسيطة. احذر الإعلانات وبرامج التثبيت المجهولة.

إذا عرضت صفحة FitGirl حزمًا منفصلة، أبقِ «اللعبة» محددة. ألغِ تحديد
«اللغات» و«خيارات»، ثم افتح «اللغات» وحدد الحزم التي تريدها. راجع
المحتوى الإضافي إن وُجد. اختر «الروابط فقط» لفحص الروابط دون بدء التنزيل
أو «بدء في Korvi Manager» لإرسال الدفعة عند اكتمال الروابط. قد يطلب
FileKeeper الانتظار لكل ملف على حدة. تستخدم الصفحات في الطابور إعداداتك المحفوظة.

يظهر كل تنزيل متعدد الملفات في صف واحد. اضغط على السهم لرؤية الملفات.
اسحب من مساحة فارغة لتحديد عدة صفوف، واضغط باستمرار على Ctrl لإضافتها
إلى التحديد. إذا ظهرت رسالة «إرسال غير مؤكد»، تحقّق من طابور التنزيل
في المدير قبل إعادة الإرسال.

خيار «بدء التورنت تلقائيًا» مفعّل افتراضيًا مع مدير Korvi. عند استخراج
مقالة جديدة من DODI أو Online-Fix، يبدأ تنزيل التورنت المطابق بعد التحقق
منه. عطّل الخيار إن كنت تفضّل الضغط على زر البدء بنفسك. للملفات المضغوطة
إعداد منفصل. يمكن للأقران رؤية عنوان IP الخاص بك واستقبال بيانات منك.

عند تعذّر الحصول على رابط مباشر، قد يبحث البدء التلقائي عن عنوان اللعبة
واسم DODI في Torrents CSV. يتحقق المدير من البصمة والاسم والحجم باستخدام
بيانات التورنت من iTorrents أو من الأقران.
يتطلب البحث نتيجة واحدة مطابقة لاسم الملف أو عنوان مشاركة DODI المرقّمة.
يتحقق المدير من الحجم الأدنى والملفات الاختيارية قبل تنزيل التورنت كاملًا.
عند وجود تحديث منفصل، تظهر نسخة الحزمة الأساسية إن كانت معروفة.
يقارن التطبيق إصدار اللعبة في صفحة Online-Fix بالإصدار المذكور في اسم التورنت.
لروابط مثل DayZavr، حدّث الإضافة والمدير معًا. ينتظر المدير العد التنازلي
ويتحقق من ملف التورنت الوحيد في مجلد MEGA العام. قد يكون الجزء الأول
ملفًا تنفيذيًا، ولا يشغّله المدير.
إذا فشل تورنت FileKeeper، أعد المحاولة من الصف نفسه. يتولى المدير
العد التنازلي. إذا كان التنزيل ينتظر المراجعة، أعد استخراج المقالة نفسها.
يستخدم المدير الصف والمجلد السابقين عند تطابق التورنت.
تطابق البيانات لا يضمن رقم الإصدار الدقيق أو المحتوى الإضافي.
اترك نافذة العد التنازلي في Zovo ظاهرة. إذا طلب موقع الاستضافة التحقق،
افتح صفحة التورنت المطابقة وأكمل التحقق واتركها مفتوحة. يمكن للبدء
التلقائي التقاط الرابط عند ظهوره للمهمة الحالية. يفحص زر إعادة المحاولة
الصفحات المعروفة مجددًا. اسمح بأذونات المواقع والتحويل عند إعادة تحميل
الإضافة. لاستلام ملف تورنت، اختر «فتح ملف التورنت واستلامه» واسمح
بإذن التنزيلات وأكمل التحقق المطلوب. اترك الملف باسمه الأصلي في مجلد
Downloads الافتراضي في حساب ويندوز. يمكن استلامه تلقائيًا خلال 15 دقيقة.
للمجلدات الأخرى اختر Open torrent من التطبيق.

في Korvi Setup اضغط Choose بجانب Folder for new downloads لتحديد المجلد.
تبقى التنزيلات السابقة في مكانها. تُحفظ ملفات الصوت في Music والفيديو في
Videos ما لم تحدد مجلدات أخرى من Import links ثم Set folders.
اختر Connections من قائمة الملف لعرض اتصالات HTTPS النشطة.
إذا حُظر تورنت، راجع اسم الملف ونوعه في رسالة المدير.

المجلد الافتراضي هو Downloads\Korvi. لتغييره، افتح Settings ثم اضغط
Choose ضمن Download location واختر المجلد، ثم اضغط Save settings.
يطبق التغيير على التنزيلات الجديدة فقط. يعيد Default المجلد الافتراضي.
اختر Full speed قبل بدء تنزيل ملف HTTP كبير. إذا كان الخادم يدعم
تنزيل الأجزاء، يكتب التطبيق البيانات في ملف مؤقت واحد ويتحقق منها بالترتيب.
يسمح وضع Full speed بما يصل إلى 16 اتصال HTTP لكل ملف و160 نظيرًا لكل
تورنت و256 نظيرًا إجمالاً. عند بطء تورنت Online-Fix العام يمكن استخدام
نسخة مطابقة من Pixeldrain مع التحقق من كل قطعة.

فعّل Extract Online-Fix games and apply Fix Repair في Settings لفك الضغط
تلقائيًا بعد الاكتمال. الخيار معطّل افتراضيًا. تتطلب أرشيفات RAR المشفرة
متعددة الأجزاء تثبيت WinRAR في Program Files. تُستخدم كلمة المرور تلقائيًا.
تُستبدل الملفات المطابقة داخل مجلد Game الجديد فقط. تبقى الأرشيفات الأصلية
ولا يشغّل التطبيق أي برنامج منها. يتحقق المدير من بصمة SHA-256 لكل ملف
إصلاح قبل نشر مجلد اللعبة. إذا فُقد ملف أو تغيّر أو حُظر، راجع قسم
Attention وأمان Windows واترك الملفات المعزولة في الحجر. تتوقف إعادة
المحاولة عند فشل التحقق من الإصلاح. للأخطاء الأخرى اختر Retry extraction
بعد معالجة السبب.

يمكنك ضبط التنزيلات المتزامنة والسرعة والساعات المحلية
والإشعارات وفك الضغط والتشغيل عند تسجيل الدخول من إعدادات تطبيق ويندوز.
اختر Exit من أيقونة التطبيق بجوار الساعة لإيقافه. حدّث التطبيق يدويًا.

يؤدي حذف التنزيل إلى حذف ملفاته الكاملة والجزئية نهائيًا. تبقى الملفات
المفكوكة. لإزالة الصفوف فقط اختر Remove from list. لحذف الملفات، حدّد
الصفوف واضغط Delete ثم أكّد الحذف.

لفتح ملف تورنت محلي اختر Open torrent في التطبيق.
راجع أسماء الملفات وأحجامها وبصمة التورنت قبل الموافقة. الاتصال بالأقران
يكشف عنوان IP وقد يرسل أجزاءً من الملفات. تطابق البصمة لا يضمن خلو
المحتوى من البرمجيات الضارة. افحص الملفات واستخدم ما يحق لك تنزيله فقط.
