# Spec 0023 — Rol yönetimi ekranı ve kullanıcıya rol atama

- Status: Shipped
- Mode: lite
- Plan: `specs/plans/0023-plan.md`
- Source: Spec 0022, C-7 bölünmesi (0022 → 0023 → 0024) ve 0022'nin ship kaydındaki "İzlenecekler" kısıtı (review 1
  F-2). İstek: "uygulama rol ve yetkilendirme mekanizması kur, en üst rol superadmin olsun, bu role sahip bir kişi
  dinamik rol tanımlaması yapsın…" (harun.ozdek, 2026-12-04). Clarify kararları C-1…C-4 aşağıda; hepsi kullanıcı
  tarafından seçildi. Öz eleştiriden E-1…E-4 işlendi; E-5 (rol listesinde sayfalama ve rol sayısı sınırı) işlenmedi,
  plana bırakıldı.
- Design: yok — mevcut panel stili kullanılır, görsel uydurulmaz (C-4).
- Spec onayı: harun.ozdek, 2026-12-04.

## Intent
Spec 0022 ile rol ve yetki modeli backend'e geldi ama rolleri yönetecek bir yer yok: herkes ya Süper Admin ya da
"Tam yetki" rolünde. Bu spec'le Süper Admin panelden rol oluşturur, adlandırır, rolün ekran yetkilerini seçer, rolü
düzenler ve siler; kullanıcılara rol atar. Başarı: bir yönetici, ör. "yalnızca logları okuyan" bir rolü panelden
tanımlayıp bir kullanıcıya atayabilir ve değişiklik o kullanıcının bir sonraki isteğinde etkilidir. Kullanıcı
yönetme yetkisi olan dar bir rol kendine tam yetkili bir hesap açamaz (0022'den kalan kısıt). Bilerek yapılmayanlar:
menü, sayfa ve düğmelerin genel olarak yetkiye göre gizlenmesi (0024), veri düzeyinde kısıtlama ve yetki
değişikliklerinin denetim geçmişi.

### Clarify kararları
- **C-1 Yeni kullanıcının rolü:** Süper Admin kullanıcı eklerken rol seçer (zorunlu). Süper Admin olmayan biri
  (Kullanıcılar: Yönet yetkisiyle) kullanıcı eklerken rol seçemez; yeni kullanıcı sabit ve yetkisiz bir role alınır ve
  Süper Admin rol atayana kadar yalnızca kendi bilgisini okur ve kendi şifresini değiştirir.
- **C-2 Rol silme:** Kullanıcısı olan bir rol silinemez; istek sebebini söyleyen bir hatayla reddedilir. Önce
  kullanıcılar başka role alınır.
- **C-3 Ekran:** Rol yönetimi ayrı bir "Roller" sayfasındadır. Kullanıcılar ekranına rol sütunu ve Süper Admin için
  rol değiştirme eklenir. "Roller" menü bağlantısı yalnızca Süper Admin'e görünür; adresi elle açan öteki kullanıcı
  "yetkiniz yok" durumunu görür. Öteki menülerin gizlenmesi 0024'te kalır.
- **C-4 Tasarım:** yok; mevcut tablo, + düğmesi ve pencere düzeni (0016/0017) kullanılır.

## Requirements
- **R-1 Sabit roller:** İki sabit rol vardır ve ikisi de değiştirilemez, silinemez:
  - **Süper Admin** (0022): bütün yetkilere sahiptir.
  - **Yetkisiz** (yeni): hiçbir yetkisi yoktur. Bu role alınan kullanıcı yalnızca kendi bilgisini okur ve kendi
    şifresini değiştirir.

  "Tam yetki" (0022) sabit değildir: düzenlenebilir ve kullanıcısı yoksa silinebilir. Koda sonradan eklenen bir
  yetkiyi yalnızca Süper Admin kendiliğinden alır; "Tam yetki" dahil öteki roller almaz, her spec bunu kendisi karara
  bağlar (E-2).
- **R-2 Rol oluşturma ve düzenleme:** Süper Admin bir rol oluşturur ya da sabit olmayan bir rolü düzenler: adı ve
  0022'nin yetki listesinden (R-1) bir seçim.
  - Ad baştaki ve sondaki boşluklar atılarak saklanır; boş olamaz, en fazla 50 karakterdir.
  - Ad, büyük/küçük harf duyarsız olarak bütün rollerde (sabitler dahil) tekildir.
  - Yetki seçimi boş olabilir.
  - Bir ekranın Yönet yetkisi seçilince aynı ekranın Görüntüle yetkisi de seçilmiş sayılır (0022 R-1).
- **R-3 Rol silme:** Süper Admin sabit olmayan ve hiçbir kullanıcısı (aktif ya da pasif) olmayan bir rolü siler.
  Kullanıcısı olan rolün silinmesi, kaç kullanıcısı olduğunu söyleyen bir hatayla reddedilir (C-2).
- **R-4 Rolleri görme:** Rol listesini yalnızca Süper Admin görür. Listede her rolün adı, sabit olup olmadığı, yetkileri
  ve kullanıcı sayısı vardır.
- **R-5 Rol atama:** Bir kullanıcının rolünü yalnızca Süper Admin değiştirir; Süper Admin rolü dahil her rolü atayabilir.
  - Süper Admin kendi rolünü değiştiremez.
  - Son aktif Süper Admin başka bir role alınamaz (0022 R-10'daki "her zaman en az bir aktif Süper Admin" değişmezi).
  - Pasif kullanıcının rolü de değiştirilebilir.
  - Değişiklik kullanıcının bir sonraki isteğinde etkilidir (0022 R-8).
- **R-6 Yeni kullanıcı (0022 R-5'i değiştirir):**
  - Süper Admin kullanıcı eklerken rolü seçer; rol seçimi zorunludur.
  - Süper Admin olmayan biri kullanıcı eklerken rol seçemez; istekle bir rol gönderirse istek 0022'nin sabit 403'üyle
    ("Bu işlem için yetkiniz yok.") reddedilir, sessizce yok sayılmaz (E-1). Yeni kullanıcı "Yetkisiz" rolünü alır (C-1).
  - Açılışta oluşturulan ilk yönetici Süper Admin olmaya devam eder (0022 R-5).
- **R-7 Kullanıcılar ekranı:** Kullanıcılar listesinde her kullanıcının rol adı görünür (Kullanıcılar: Görüntüle
  yetkisi yeter). Rol değiştirme ve eklerken rol seçme yalnızca Süper Admin'e sunulur.
- **R-8 Backend koruması:** Rolleri okuma, oluşturma, düzenleme, silme ve kullanıcıya rol atama yalnızca Süper Admin'e
  açıktır; öteki kullanıcılar 0022'deki sabit 403'ü alır ("Bu işlem için yetkiniz yok.") ve işlem yapılmaz. Yeni işlemler
  0022 R-7'deki eksiksiz eşlemeye dahildir.
- **R-9 Belgelenmiş:** "Yetkisiz" rolü, rol yönetimi ve atama kuralları ile 0022 R-5'in değişmesi `docs/domain.md`'de
  anlatılır.

## User experience
- **Flow:**
  1. Süper Admin üst menüde "Log kaynakları"ndan sonra gelen "Roller" bağlantısını seçer. Bağlantı yalnızca Süper
     Admin'e görünür (C-3).
  2. Başlık satırının sağ ucundaki + düğmesi (erişilebilir adı ve ipucu "Rol ekle") "Rol ekle" penceresini açar:
     "Rol adı" alanı ve ekran başına Görüntüle/Yönet onay kutuları. Yalnızca okunan ekranlarda (Dashboard, Loglar)
     yalnızca Görüntüle vardır. Yönet işaretlenince aynı ekranın Görüntüle kutusu işaretli ve değiştirilemez olur.
  3. "Kaydet" ile rol listeye eklenir, pencere kapanır.
  4. Sabit olmayan bir rolün satırında "Düzenle" (aynı pencere, mevcut değerlerle) ve "Sil" (onay penceresi) vardır.
     Sabit rollerin satırında düğme yoktur; satırda "Sabit rol" etiketi görünür.
  5. Kullanıcılar ekranında Süper Admin için her satırda (kendi satırı hariç) "Rolü değiştir" düğmesi vardır; pencerede
     rol listesinden seçim yapılır ve "Kaydet" ile kaydedilir.
     Süper Admin rolü seçilince pencerede "Bu kullanıcı bütün yetkileri ve rol yönetimini alır." uyarısı görünür; ayrı
     bir onay adımı yoktur (E-4). Kullanıcı ekleme formunda Süper Admin için zorunlu bir
     "Rol" seçimi vardır; varsayılan seçim yoktur.
- **States:**
  - Roller ekranı: yükleniyor; liste yüklenemedi ("yeniden dene" ile); yalnızca sabit roller varken liste yine
    görünür ve altında "Henüz özel rol yok" yazar; dolu; yetkiniz yok (Süper Admin olmayan kullanıcı adresi elle
    açtığında "Bu sayfayı görme yetkiniz yok." ve liste gösterilmez).
  - Rol satırı: ad, "Sabit rol" etiketi (sabitse), yetkilerin Türkçe adları (Süper Admin için "Bütün yetkiler",
    yetkisiz rol için "Yetki yok"), kullanıcı sayısı. Sıralama: önce Süper Admin, sonra Yetkisiz, sonra öteki roller
    ada göre alfabetik.
  - Rol ekle/düzenle penceresi: form; kaydediliyor ("Kaydediliyor…", ikinci kez seçilemez); alan hatası (boş ad, 50
    karakterden uzun ad, kullanılan ad); genel hata ("İşlem şu anda yapılamıyor. Lütfen biraz sonra yeniden
    deneyin."); düzenlenen rol bu arada silinmişse "Rol bulunamadı." ve pencere kapanınca liste yenilenir.
  - Sil onay penceresi: onay bekliyor ("<ad> rolü silinsin mi?"); işleniyor; kullanıcısı olan rol hatası ("Bu rolde
    N kullanıcı var. Önce kullanıcıları başka bir role alın."); genel hata. Hatalarda pencere açık kalır, rol
    değişmez.
  - Kullanıcılar ekranı: yeni "Rol" sütunu (herkes için). "Rolü değiştir" penceresi: seçim; Süper Admin seçiliyken uyarı
    (E-4); kaydediliyor; hata (son
    aktif Süper Admin, genel hata). Ekleme formu: Süper Admin'de rol seçilmeden kaydedilirse "Rol seçin." alan hatası;
    Süper Admin olmayan kullanıcıda rol alanı yoktur ve formun altında "Yeni kullanıcı 'Yetkisiz' rolüyle eklenir; rolü
    Süper Admin atar." notu vardır.
  - Oturum yok ya da düştü: giriş ekranına yönlenir (mevcut davranış).
- **Design reference:** yok — yukarıdaki akış tasarımdır; + düğmesi ve pencereler 0016/0017'deki düzeni izler.
- **Accessibility:** Ekranların tamamı klavyeyle kullanılır. Pencereler modaldır: açılınca odak ilk alana gider, Tab
  pencere dışına çıkmaz, Esc ve "Vazgeç"/× kapatır, kapanınca odak açan düğmeye döner; açan satır artık yoksa +
  düğmesine döner. Onay kutuları ekran adı ve yetki türüyle etiketlidir (ör. "Log kaynakları: Yönet") ve ekran başına
  bir grup olarak duyurulur; değiştirilemez Görüntüle kutusu devre dışı olarak duyurulur. Alan hataları alanlara
  bağlıdır ve duyurulur. Açık ve koyu temada WCAG 2.1 AA ihlali yoktur; 320 px'te taşma yoktur.

## Constraints & out of scope
- **Karar değişikliği:** 0022 R-5'teki "panelden eklenen kullanıcı 'Tam yetki' rolünü alır" kuralı bu spec'le
  değişir (R-6). `specs/done/0022-…` değişmeden kalır; değişiklik `docs/domain.md`'ye yazılır.
- **Geçiş:** Mevcut kullanıcıların rolü değişmez; "Yetkisiz" rolü eklenir ve başlangıçta kullanıcısı yoktur.
- **"Yetkisiz" kullanıcının paneli (E-3):** 0024'e kadar bu kullanıcı, açtığı sayfalarda o sayfanın mevcut hata
  durumunu görür. Anlamlı bir "henüz yetkiniz yok" görünümü 0024'ün işidir.
- **Out of scope:** menü, sayfa ve düğmelerin genel olarak yetkiye göre gizlenmesi ("Roller" bağlantısı ve
  Kullanıcılar ekranındaki rol denetimleri dışında; 0024); bir kullanıcıya birden fazla rol; veri düzeyinde
  kısıtlama; yetki değişikliklerinin denetim geçmişi; yetki listesinin panelden değiştirilmesi; rol kopyalama;
  eşzamanlı düzenlemede çakışma uyarısı (son kaydeden kazanır).
- **Split:** proposed 0023a (Roller ekranı) + 0023b (rol atama); kept as one — harun.ozdek, 0022 C-7 kararı; özel
  roller R-6'daki "Yetkisiz" kuralı olmadan çıkarsa 0022 F-2'deki yetki yükseltme açığı canlıda açık kalırdı.

## Acceptance criteria
- [x] AC-1 — Süper Admin geçerli adla ve seçilmiş yetkilerle rol oluşturur; rol listede görünür. Yalnızca Yönet seçilen
  ekranın Görüntüle yetkisi de rolde etkindir. (R-2)
- [x] AC-2 — Boş ad, yalnızca boşluk ve 51 karakterlik ad reddedilir; 50 karakterlik ad kabul edilir. Var olan bir adın
  büyük/küçük harf farklı yazımı (sabit rollerin adları dahil) "kullanılan ad" hatasıyla reddedilir. Reddedilen
  istekte rol oluşmaz. (R-2)
- [x] AC-3 — Süper Admin sabit olmayan bir rolün adını ve yetkilerini değiştirir; o roldeki kullanıcının aynı oturumla
  yaptığı bir sonraki istek yeni yetkiye göre değerlendirilir. (R-2, R-5)
- [x] AC-4 — Süper Admin ve Yetkisiz rolleri düzenlenemez ve silinemez; istek reddedilir, rol değişmez. "Tam yetki"
  düzenlenebilir ve kullanıcısı yokken silinebilir. (R-1)
- [x] AC-5 — Kullanıcısı olmayan rol silinir. Kullanıcısı olan (yalnızca pasif kullanıcısı olsa da) rolün silinmesi,
  kullanıcı sayısını söyleyen hatayla reddedilir ve rol değişmez. (R-3)
- [x] AC-6 — Süper Admin bir kullanıcının rolünü değiştirir (Süper Admin rolüne almak dahil, pasif kullanıcıda da);
  kullanıcının aynı oturumla yaptığı bir sonraki istek yeni role göre değerlendirilir. (R-5)
- [x] AC-7 — Süper Admin kendi rolünü değiştiremez. Son aktif Süper Admin başka role alınamaz ve sebebini söyleyen
  hatayla reddedilir; başka bir aktif Süper Admin varken Süper Admin bir başka Süper Admin'i başka role alabilir. (R-5)
- [x] AC-8 — Süper Admin kullanıcı eklerken rol seçmezse istek reddedilir; seçtiği rolle kullanıcı eklenir. Süper Admin
  olmayan ama Kullanıcılar: Yönet yetkisi olan kullanıcının eklediği kullanıcı "Yetkisiz" roldedir; aynı istekte bir rol
  gönderirse istek sabit 403 ile reddedilir ve kullanıcı oluşmaz. "Yetkisiz" roldeki kullanıcı yalnızca kendi bilgisini okur ve kendi
  şifresini değiştirir, öteki her panel isteğinde 403 alır. (R-1, R-6)
- [x] AC-9 — Süper Admin olmayan kullanıcı (bütün yetkilere sahip "Tam yetki" dahil) rolleri okuma, oluşturma,
  düzenleme, silme ve rol atamada 0022'nin sabit 403'ünü alır; veritabanı değişmez. Yeni işlemler eşleme testinde
  yetkiye bağlı görünür. (R-4, R-8)
- [x] AC-10 — Roller ekranı Süper Admin için listeyi R-4 ve States'teki sırayla ve alanlarla gösterir; yalnızca sabit
  roller varken "Henüz özel rol yok" görünür; liste yüklenemezse "yeniden dene" görünür. Süper Admin olmayan kullanıcı
  menüde "Roller" bağlantısını görmez ve adresi açınca "Bu sayfayı görme yetkiniz yok." görür. (R-4, C-3)
- [x] AC-11 — Roller ekranında ekleme, düzenleme ve silme akışları ile bütün pencere durumları (kaydediliyor, alan
  hataları, kullanıcısı olan rol hatası, genel hata, rol bulunamadı) States'teki gibi çalışır; Yönet işaretlenince
  Görüntüle işaretli ve devre dışı olur. (R-2, R-3)
- [x] AC-12 — Kullanıcılar ekranında Rol sütunu herkese görünür. Süper Admin için "Rolü değiştir" (kendi satırı hariç;
  Süper Admin seçilince uyarı görünür) ve
  zorunlu rol seçimi vardır; Süper Admin olmayan kullanıcıda bunlar yoktur ve "Yetkisiz" notu görünür. (R-7)
- [x] AC-13 — Pencereler klavyeyle kullanılır (odak, Tab tuzağı, Esc, odağın dönüşü), onay kutuları ve alan hataları
  duyurulur; açık ve koyu temada axe taramasında WCAG 2.1 AA ihlali yoktur; 320 px'te taşma yoktur. (Accessibility)
- [x] AC-14 — Mevcut panel ve e2e testlerinin davranış iddiaları değişmeden geçer; yalnızca 0022 R-5'e dayanan "yeni
  kullanıcı Tam yetki alır" iddiaları R-6'ya göre güncellenir. (R-6)

## Definition of Done
- [x] Every acceptance criterion mapped to proof (test or reproducible observation)
- [x] `scripts/check` green
- [x] Independent review done; real findings fixed, noise rejected with written rationale
- [x] Docs / ADRs updated if behavior or architecture changed
- [x] Spec moved to `specs/done/` (it becomes immutable there)

## Scorecard (fill at ship — honest numbers make the process improvable)
| Metric | Value |
|---|---|
| Spec revisions | 0 |
| Fix rounds | 2 |
| Review findings: real / noise | 11 / 0. R1 real: F-1..F-8 (F-2: rol silme ile ekleme yarışında 500; F-3: null yetki öğesinde 500). R2 real: R2-1..R2-3. R3: temiz. VERIFY: B-1..B-3 test boşluğu, testle kapatıldı. |
| Regressions introduced | 1, ship öncesi yakalandı: layout'un `/api/me` beklemesi 0004 AC-11 "yükleniyor" durumunu bozdu; tam check yakaladı, `63df28c` ile düzeltildi. |
| Bugs escaped to production | 0 |

## VERIFY ve ship kararları (harun.ozdek, 2026-12-07)
Ayrıntılı triage ve verify kayıtları için plana bakın: `specs/plans/0023-plan.md`, "Review 1/2 triage", "Review 3" ve
"Verify" bölümleri. Kriter ↔ test haritası planın "Criterion ↔ test map" bölümündedir.

- **Kanıt:** HEAD 6ff9d5a'da tam check `CHECK GREEN (full, 9 steps, 1260 s)`: birim 376 (Architecture 6, Domain 168,
  Application 177, Api 25), entegrasyon 324, e2e 159; başarısız ve atlanan test yok. Sonraki commit yalnızca spec ve
  plan belgelerini değiştirir.
- **AC-1..AC-14:** hepsi kanıtlı. AC-9'un beş Süper Admin ucu `AC9_*` Theory'sinde hem "Tam yetki" ile 403 hem Süper
  Admin ile başarı olarak sınanıyor; eşleme testi `SuperAdminOnlyMetadata`'yı tanıyor.
- **AC-14:** Mevcut testlerde değişen iddialar yalnızca R-6'ya dayananlar (D-5) ve kurulumdan türetilen "ekleyen"
  (D-3); hiçbir assert zayıflatılmadı.
- **Bozma kontrolü:** F-2, F-3 ve R2-1 düzeltmeleri geri alınınca testler düştü (23503, 500, 3/3). VERIFY'da eklenen
  B-1..B-3 testleri ilgili kod geçici olarak bozulunca düştü; bozma commit edilmedi.
- **B-4 (kabul, kanıt sınırı, D-4):** Son aktif Süper Admin'i başka role alma reddinin HTTP 409 yanıtı sırayla
  kurulamaz. Kural handler düzeyinde kanıtlı (`RolYonetimiTestleri.AC7_Iki_super_admin_*`,
  `RolHandlerTestleri.Rol_degistirme_son_aktif_*`); 409 eşlemesi HTTP'de sınanan "kendi rolü" vakasıyla ortak dal.
- **B-5 (kabul, AC dışı):** F-5'in (`/kullanicilar` kendi bilgisi okunamazsa hata) testi yok.
- **İzlenecekler:**
  - Panelde yetkiye göre gösterme ve gizleme; "Yetkisiz" kullanıcıya anlamlı bir görünüm (0024, E-3).
  - E-5: rol listesinde sayfalama ve sınır yok (plan risk 8); gerekirse ayrı CHANGE.
