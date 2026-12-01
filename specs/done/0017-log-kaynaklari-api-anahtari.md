# Spec 0017 — Log kaynakları: uygulama ekleme ve API anahtarı yönetimi

- Status: Shipped
- Mode: lite
- Plan: `specs/plans/0017-plan.md`
- Source: sohbet isteği "loglari yazabilmek için 3. parti uygulama api vererek yapıyı daha öncesinde
  oluşturmuştun şimdi ise bu endpoint gelebilmesi için uygulama ekleme ve bu uygulamaya özgü bir key
  oluşturup logları alma ve log geldiğinde bu keyle oturum açma logu yazacak ekranı yap" (harun.ozdek,
  2026-11-30). 0001'in kapsam dışı bıraktığı "API anahtarı oluşturma, listeleme ve iptal etme ekranı" bu
  spec'tir. İsteğin "log geldiğinde oturum açma logu" kısmı Spec 0018'dir (split, E-8).
- Clarify kararları (harun.ozdek, 2026-11-30), önerilerle kabul edildi:
  - **C-1:** Log gönderen uygulamalar "İzlenen uygulamalar"dan ayrı bir ekranda yönetilir ("Log
    kaynakları"). Sağlık adresi istenmez; 0005/0016 kuralları değişmez. ServiceName aynı olduğu için
    loglar, sağlık durumu ve log kaynağı aynı adla eşleşir.
  - **C-2:** "Oturum açma logu": bir anahtarla ilk log kabul edildiğinde AIHub kendi adına tek bir `Info`
    kayıt yazar; ekranda "Son log alınma" zamanı görünür. Her gelen log için ek kayıt yazılmaz. (Spec 0018.)
  - **C-3:** Bir kaynağın en fazla bir aktif anahtarı vardır. "Anahtarı yenile" yeni anahtar üretir ve
    eskisini anında iptal eder; "Anahtarı iptal et" anahtarı kapatır. Ham anahtar yalnızca bir kez
    gösterilir. Kabul edilen risk: anahtar değişirken uygulama, yeni anahtar kendisine girilene kadar
    log gönderemez.
  - **C-4:** Rol ayrımı yoktur (V1); giriş yapmış her kullanıcı kaynak ekler, anahtar yeniler ve iptal
    eder. Kimin yaptığı kaydedilir.
- Self-critique kararları (harun.ozdek, 2026-11-30), önerilerle kabul edildi: **E-1** elle eklenmiş
  mevcut anahtarlar listede kaynak olarak görünür (ekleyen "Sistem"), yenile/iptal o ServiceName'in bütün
  aktif anahtarlarını kapatır (R-5); **E-2** `AIHub.Api` ve `AIHub.Panel` kaynak olarak eklenemez (R-1);
  **E-3** ServiceName tekliği 0005'teki karşılaştırmayla aynıdır (R-1); **E-4** anahtar penceresi
  kapatılırken ek onay yok; kaybolan anahtar "Anahtarı yenile" ile yenilenir; **E-5** pano erişimi yoksa
  "Kopyalanamadı" mesajı (UX); **E-6** ekran kendiliğinden yenilenmez; **E-7** eşzamanlı ilk logda tek
  bağlantı kaydı (Spec 0018); **E-8** split: 0017 (bu spec) + 0018 (ilk bağlantı kaydı, son log alınma).
- Design: yok. Tasarım bağlantısı verilmedi; mevcut panel stili ve 0016'daki + düğmesi / pencere düzeni
  kullanılır, görsel uydurulmaz.
- Spec onayı: harun.ozdek, 2026-11-30.

## Intent
Kurum içindeki ve 3. parti uygulamaların AIHub'a log gönderebilmesi için bir API anahtarı gerekiyor;
bugün bu anahtar yalnızca veritabanına elle eklenerek oluşturulabiliyor. Operasyon ekibi panelde bir
"Log kaynakları" ekranından uygulamayı ServiceName'iyle ekleyip ona özgü bir anahtar üretmek ve anahtarı
gerektiğinde yenilemek ya da iptal etmek istiyor. Başarı şudur: eklenen uygulama ekranda bir kez
gösterilen anahtarla log gönderir ve loglar o uygulamanın adıyla kabul edilir; iptal edilen anahtar
anında reddedilir. Log kabulünün kuralları (0001), sağlık izleme ve rate limiting bu işte değişmez;
uygulamanın bağlandığını gösteren kayıt Spec 0018'dir.

## Requirements
- **R-1 Log kaynağı:** Log kaynağı bir ServiceName'dir.
  - ServiceName log kayıtlarındaki kurala uyar: kırpılarak saklanır, kırpılmış hâliyle boş olamaz ve
    izlenen uygulamalardaki uzunluk sınırını aşamaz.
  - Bir ServiceName en fazla bir kez log kaynağı olur; teklik 0005'teki karşılaştırmayla aynıdır (E-3).
  - AIHub'ın kendi adları (`AIHub.Api`, `AIHub.Panel`) log kaynağı olarak eklenemez (E-2).
  - Aynı ServiceName'in "İzlenen uygulamalar"da da bulunması serbesttir; biri diğerini gerektirmez.
- **R-2 Anahtar üretimi:** Kaynak eklendiğinde ona özgü bir API anahtarı üretilir. Anahtar tahmin
  edilemez (yüksek entropili rastgele değer) ve yalnızca üretildiği anda bir kez gösterilir. AIHub ham
  anahtarı saklamaz ve bir daha gösteremez (`docs/security.md`, hash). Ham anahtar hiçbir log satırına,
  hata mesajına ya da sonraki yanıta girmez. Anahtar bir log içeriğinde (Message, StackTrace, Metadata)
  geçerse 0001'deki API anahtarı maskelemesiyle maskelenir.
- **R-3 Anahtarla log kabulü:** Üretilen anahtarla yapılan gönderim 0001'deki kurallarla kabul edilir;
  kaydın ServiceName'i anahtarın kaynağıdır (0001 R-2).
- **R-4 Yenileme ve iptal:** Bir kaynağın en fazla bir aktif anahtarı vardır.
  - "Anahtarı yenile": yeni anahtar üretilir ve bir kez gösterilir; eski anahtar aynı anda iptal olur.
  - "Anahtarı iptal et": aktif anahtar iptal olur; kaynağın aktif anahtarı kalmaz. Sonradan
    "Anahtarı yenile" ile yeni anahtar alınabilir.
  - İptal anında etkilidir (0001 R-8): iptal edilen anahtarla yapılan sonraki gönderim yetkisiz yanıtı
    alır, kayıt oluşmaz.
  - İki işlem de onay ister; onay penceresi işlemin bağlı uygulamanın log gönderimini keseceğini söyler.
- **R-5 Mevcut anahtarlar (E-1):** Bu spec'ten önce elle oluşturulmuş anahtarların ServiceName'leri
  listede log kaynağı olarak görünür; ekleyen "Sistem", ekleme zamanı o ServiceName'in en eski
  anahtarının oluşturulma zamanıdır. Durumları, aktif anahtarı varsa "Aktif", yoksa "İptal edildi"dir.
  Bir ServiceName'in birden çok aktif anahtarı varsa "Anahtarı yenile" ve "Anahtarı iptal et" hepsini
  kapatır. Bu kaynakların ServiceName'i yeniden eklenemez (zaten kaynaktır).
- **R-6 Kayıt bilgisi:** Kaynağı kimin, ne zaman eklediği ve anahtarı en son kimin, ne zaman ürettiği ya
  da iptal ettiği saklanır ve listede görünür.
- **R-7 Yetki:** Kaynak ekleme, anahtar yenileme ve iptal yalnızca panel oturumuyla yapılır; servis API
  anahtarı bu işlemleri yapamaz (iki ayrı yüzey, `docs/security.md`). Oturumsuz kullanıcı ekranı
  göremez. Rol ayrımı yoktur.

## User experience
- **Flow:**
  1. Kullanıcı üst menüde "İzlenen uygulamalar"dan sonra gelen "Log kaynakları" bağlantısını seçer.
  2. Başlık satırının sağ ucundaki + düğmesi (erişilebilir adı ve ipucu "Log kaynağı ekle") "Log kaynağı
     ekle" penceresini açar; tek alan ServiceName'dir.
  3. "Kaydet" seçilince pencere anahtar görünümüne geçer: anahtar salt okunur bir alanda, yanında
     "Kopyala" düğmesi ve "Bu anahtar bir daha gösterilmez. Şimdi kopyalayıp uygulamanıza girin."
     uyarısı vardır. "Kapat" ile pencere kapanır (ek onay sorulmaz, E-4), kaynak listede görünür.
  4. Listedeki satırda "Anahtarı yenile" ve "Anahtarı iptal et" düğmeleri vardır; ikisi de onay
     penceresi açar. Yenilemede anahtar 3. adımdaki gibi bir kez gösterilir. İptal edilmiş satırda
     yalnızca "Anahtarı yenile" vardır.
- **States:**
  - Ekran: yükleniyor; liste yüklenemedi ("yeniden dene" ile); boş ("Henüz log kaynağı yok"); dolu.
    Ekran kendiliğinden yenilenmez; sayfa yenilenince güncel liste gelir (E-6).
  - Satır: ServiceName, anahtar durumu (Aktif / İptal edildi), ekleyen ve zaman, anahtarı son
    üreten/iptal eden ve zaman. Sıralama ServiceName'e göre alfabetiktir.
  - Ekleme penceresi: boş form; kaydediliyor ("Kaydediliyor…", ikinci kez seçilemez); alan hatası
    (geçersiz ServiceName, AIHub'ın kendi adı, zaten kaynak olan ServiceName); genel hata ("İşlem şu
    anda yapılamıyor. Lütfen biraz sonra yeniden deneyin."); anahtar gösterimi.
  - Kopyala: başarılıysa "Kopyalandı"; pano erişimi yoksa "Kopyalanamadı, anahtarı seçip elle
    kopyalayın." (E-5). Anahtar alanı her durumda seçilebilir.
  - Onay penceresi (yenile / iptal): onay bekliyor; işleniyor; genel hata (pencere açık kalır, anahtar
    değişmez).
  - Oturum yok ya da düştü: giriş ekranına yönlenir (mevcut davranış).
- **Design reference:** yok — yukarıdaki akış tasarımdır; + düğmesi ve pencere 0016'daki düzeni izler.
- **Accessibility:** Ekranın tamamı klavyeyle kullanılır. Pencereler modaldır: açılınca odak ilk
  alana (anahtar görünümünde anahtar alanına) gider, Tab pencere dışına çıkmaz, Esc ve "Vazgeç"/×
  kapatır (anahtar görünümünde Esc ve × "Kapat" gibi davranır), kapanınca odak açan düğmeye döner;
  açan satır artık yoksa + düğmesine döner. Alan hataları alanlara bağlıdır ve duyurulur; "Kopyalandı"
  ve "Kopyalanamadı" duyurulur. Açık ve koyu temada WCAG 2.1 AA ihlali yoktur; 320 px'te taşma yoktur.

## Constraints & out of scope
- **Güvenlik:** Ham anahtar yalnızca üretim yanıtında bir kez taşınır ve yanıt önbelleğe alınmaz
  (`Cache-Control: no-store`). Hash dışında anahtar hiçbir yerde saklanmaz.
- **Kabul edilen risk (C-3):** Yenileme/iptal ile bağlı uygulama yeni anahtar girilene kadar log
  gönderemez; kesintisiz anahtar geçişi (iki aktif anahtar) yoktur. Kopyalanmadan kapatılan anahtar
  geri getirilemez; yenisi üretilir (E-4).
- **Kapsam dışı:**
  - İlk bağlantı kaydı ve "Son log alınma" (Spec 0018).
  - Rate limiting (0001'deki gibi ayrı spec; ürüne çıkmadan önce zorunlu olmaya devam eder).
  - Rol / yetki mekanizması.
  - Log kaynağını silme ya da ServiceName'ini değiştirme (iptal yeterli; ad değişikliği eski loglarla
    eşleşmeyi bozar).
  - Kaynak başına birden çok anahtar (R-5'teki eski anahtarlar hariç), anahtara süre sonu verme.
  - Log kaynağının "İzlenen uygulamalar"a otomatik eklenmesi ya da tersi.
  - Kaynak satırından Loglar ekranına filtreli bağlantı.
  - Java/.NET istemci kütüphaneleri.
- **Split (E-8):** proposed 0017 (kaynak ve anahtar yönetimi) → 0018 (ilk bağlantı kaydı, son log
  alınma); kabul edildi — harun.ozdek, 2026-11-30. 0018, 0017 ship edildikten sonra planlanır.

## Acceptance criteria
- [x] AC-1 — Giriş yapmış kullanıcı üst menüde "İzlenen uygulamalar"dan sonra "Log kaynakları"
  bağlantısını görür. Ekran boşken "Henüz log kaynağı yok" yazar; liste yüklenemezse "yeniden dene"
  seçeneği görünür ve seçilince liste yeniden yüklenir. Oturumsuz kullanıcı ekrana gidince giriş
  ekranına yönlenir.
- [x] AC-2 — + düğmesiyle açılan pencerede geçerli bir ServiceName kaydedilince anahtar bir kez
  gösterilir ("Kopyala" ve uyarı metniyle); "Kapat" ile pencere kapanınca kaynak listede "Aktif" durumla,
  ekleyen ve zamanla görünür. Pencere yeniden açıldığında ya da sayfa yenilendiğinde anahtar bir daha
  görünmez. Baştaki/sondaki boşluklar kırpılarak saklanır.
- [x] AC-3 — Boş/yalnızca boşluk ya da sınırı aşan ServiceName, `AIHub.Api`/`AIHub.Panel` ve zaten log
  kaynağı olan ServiceName (0005'teki karşılaştırmayla) alan yanında reddedilir; sınırdaki uzunluk kabul
  edilir. Reddedilen kayıtta pencere açık kalır, değer korunur, kaynak eklenmez ve anahtar üretilmez.
  Sistem yanıt vermezken genel hata mesajı görünür.
- [x] AC-4 — Gösterilen anahtarla yapılan geçerli gönderim kabul edilir ve kayıt o kaynağın
  ServiceName'iyle saklanır (gövdede başka ad gönderilse de).
- [x] AC-5 — "Anahtarı yenile" onaylanınca yeni anahtar bir kez gösterilir; eski anahtarla yapılan
  gönderim yetkisiz yanıtı alır ve kayıt oluşmaz; yeni anahtarla gönderim kabul edilir. Onay penceresinde
  "Vazgeç" seçilirse anahtar değişmez ve eski anahtar çalışmaya devam eder.
- [x] AC-6 — "Anahtarı iptal et" onaylanınca satır "İptal edildi" gösterir; iptal edilen anahtarla
  yapılan sonraki gönderim yetkisiz yanıtı alır ve kayıt oluşmaz. İptal edilmiş kaynakta "Anahtarı
  yenile" yeni aktif anahtar üretir.
- [x] AC-7 — Satırda anahtarı en son üreten/iptal eden kullanıcı ve zaman görünür.
- [x] AC-8 — Elle oluşturulmuş anahtarı olan bir ServiceName listede ekleyen "Sistem" ile görünür; o
  ServiceName iki aktif anahtar taşıyorsa "Anahtarı iptal et" ikisini de kapatır (iki anahtarla gönderim
  de yetkisiz yanıtı alır), "Anahtarı yenile" ikisini kapatıp tek yeni anahtar üretir.
- [x] AC-9 — Panel oturumu olmadan ya da servis API anahtarıyla kaynak listeleme, ekleme, yenileme ve
  iptal istekleri yetkisiz yanıtı alır ve hiçbir değişiklik olmaz. Ham anahtar hiçbir hata yanıtında,
  süreç logunda ya da liste yanıtında bulunmaz; anahtar bir gönderimin Message'ında geçerse maskelenmiş
  saklanır. Anahtarı taşıyan yanıt önbelleğe alınmaz.
- [x] AC-10 — Ekleme, anahtar gösterimi ve onay pencereleri yalnızca klavyeyle kullanılır; odak
  pencerede kalır ve kapanınca açan düğmeye döner; alan hataları, "Kopyalandı" ve "Kopyalanamadı"
  duyurulur; açık/koyu temada axe ihlali yoktur ve 320 px'te taşma yoktur.

## Definition of Done
- [x] Every acceptance criterion mapped to proof (test or reproducible observation)
- [x] `scripts/check` green
- [x] Independent review done; real findings fixed, noise rejected with written rationale
- [x] Docs / ADRs updated if behavior or architecture changed (`docs/domain.md` terim, `docs/security.md`
      anahtar yönetimi)
- [x] Spec moved to `specs/done/` (it becomes immutable there)

## Scorecard (fill at ship — honest numbers make the process improvable)
| Metric | Value |
|---|---|
| Spec revisions | 0 |
| Fix rounds | 2 |
| Review findings: real / noise | 10 / 0. R1: F-1…F-4, N-1, N-2 (6). R2: R2-2, R2-3 düzeltildi; R2-1 kabul edilen risk (3). R3: N-1 (1). |
| Regressions introduced | 0. BUILD'de bulunup aynı adımda düzeltildi: ortak pencere kabuğunda geç gelen `close` olayı içeriği siliyordu; 0016'yı da etkileyebilirdi. |
| Bugs escaped to production | 0 |

## VERIFY ve ship kararları (harun.ozdek, 2026-12-01)
Ayrıntılı triage kayıtları için plana bakın: `specs/plans/0017-plan.md`, "Review 1/2/3 triage" bölümleri.

- **Kanıt:** HEAD 5ad5ed4'te tam check `CHECK GREEN (full, 9 steps, 1085 s)`: entegrasyon 234, e2e 133. Ekran görüntüleri VERIFY'da sohbette gösterildi.
- **G-1, AC-10'daki "320 px'te taşma yok" (kabul edilen sapma):**
  - Ekranın içeriği (`main`) ve pencereler 320 px'e sığıyor.
  - Üst menü 320 px'te taşıyor: sayfa 666 px. Taşma 0017'den önce de vardı: "Log kaynakları" bağlantısı olmadan 589 px; `/logs` ve `/izlenen-uygulamalar` dahil her ekranda var.
  - Menünün dar ekran düzeni ayrı bir CHANGE olarak ele alınacak.
- **G-2:** "Yükleniyor…" ve "Kaydediliyor…" durumları doğrudan assert edilmiyor. Kabul edildi; düşük risk.
- **G-4, 0017 dışında:** İki kararsız test birer kez düştü: `HttpHealthProbeTestleri…zaman_asimidir` (alt sınırda pay yok) ve e2e `izlenen-uygulamalar.spec.ts:172` (0012 CB-6, 0019'da da kayıtlı). Ayrı bir R-03 işi olarak izlenecek.
