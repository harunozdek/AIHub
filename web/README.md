# AIHub paneli

Log paneli, kullanıcı yönetimi ve uygulama sağlık izleme (Next.js). Spec'ler:
`specs/done/0002-log-panel.md`, `specs/done/0004-yerel-kullanici-girisi.md`,
`specs/done/0005-saglik-izleme.md`, `specs/done/0006-dashboard.md`. Testler: `web/e2e/`. Doğrulama her zaman `./scripts/check`
ile yapılır (repo kökünden).

## Paneli yerelde çalıştırma

Panel tek başına çalışmaz. Üç parça birlikte ayakta olmalıdır:
1. PostgreSQL ve RabbitMQ (Spec 0020'den beri log kuyruğu RabbitMQ'dur; Redis gerekmez).
2. API.
3. Panel.

Giriş, AIHub'ın kendi kullanıcı hesaplarıyla yapılır; harici bir kimlik sağlayıcısı gerekmez (ADR 0002).
Aşağıdaki adresler `web/.env.example` ve `src/AIHub.Api/Properties/launchSettings.json` ile uyumludur.

**Önkoşullar:**
- Docker (Docker Desktop).
- .NET 10 SDK (`global.json`).
- Node 24 (`web/.nvmrc`, `package.json` › `engines`).
- `openssl`: Git Bash'te zaten var.

API ve panel terminali bırakmaz. Her birini **ayrı bir terminalde, repo kökünden** başlatın.

### 1. PostgreSQL

```bash
docker run -d --name aihub-dev-pg -p 5432:5432 \
  -e POSTGRES_USER=aihub -e POSTGRES_PASSWORD=aihub-dev -e POSTGRES_DB=aihub postgres:17-alpine
```

5432'de zaten bir PostgreSQL çalışıyorsa iki seçeneğiniz var:
- O sunucuda ayrı bir `aihub` veritabanı açın.
- Yeni container'ı başka bir portta başlatın (ör. `-p 5433:5432`).

İkisinde de bağlantı dizesini buna göre yazın.

### RabbitMQ (zorunlu, Spec 0019 ve Spec 0020)

Kabul edilen loglar RabbitMQ kuyruğuna (`aihub.logs`) yazılır ve oradan veritabanına aktarılır (ADR 0004).
RabbitMQ ayarı olmadan API başlamaz. Aracı çalışmıyorsa API açılır ama log kabul etmez (503) ve `/health`
sağlıksız döner.

**Aracıyı başlatma.** Repo kökünden:

```bash
cp .env.example .env          # RABBITMQ_USER ve RABBITMQ_PASSWORD'ü doldurun (.env git'e girmez)
docker compose up -d          # başlat
docker compose down           # durdur (kuyruklar ve kalıcı mesajlar volume'da kalır)
docker compose down -v        # durdur ve veriyi sil
```

- Kullanıcı adı ya da şifre tanımsızsa `docker compose up` eksik değişkenin adını yazarak durur. Aracı
  varsayılan `guest` hesabıyla açılmaz.
- Portlar yalnızca `127.0.0.1`'e açılır: mesaj portu 5672, yönetim arayüzü
  <http://localhost:15672> (`.env`'deki kullanıcıyla giriş yapılır).
- Port doluysa `.env`'de `RABBITMQ_AMQP_PORT` / `RABBITMQ_MANAGEMENT_PORT` değerlerini değiştirin.
  Mesaj portunu değiştirdiyseniz backend'deki `RabbitMq:Port`'u da aynı değere ayarlayın.
- Kullanıcı adı ve şifre yalnızca veri volume'u **ilk oluşturulurken** uygulanır. Sonradan `.env`'de
  değiştirirseniz aracı eski bilgilerle açılır ve giriş 401 döner. Kullanıcı adını değiştirdiyseniz
  `docker compose down -v` ile veriyi silip yeniden başlatın. Yalnızca şifreyi değiştirdiyseniz aynısını
  yapabilir ya da şifreyi aracıda değiştirebilirsiniz:
  `docker compose exec rabbitmq rabbitmqctl change_password <kullanıcı> <yeni şifre>`.

**Aracıyı doğrulama** (tek komut, kabuktan bağımsız; container'ın içinde koşar):

```bash
docker compose exec rabbitmq rabbitmq-diagnostics -q check_port_connectivity
```

Kimlik bilgisini de doğrulamak için yönetim arayüzüne `.env`'deki kullanıcıyla giriş yapın ya da Git
Bash'te `curl -fsS -u '<kullanıcı>:<şifre>' http://127.0.0.1:<yönetim portu>/api/whoami` çalıştırın.
Yönetim portu varsayılan olarak 15672'dir; `.env`'de değiştirdiyseniz `RABBITMQ_MANAGEMENT_PORT` değerini
yazın. Şifreyi tek tırnak içinde yazın. `.env`'i kabuğa `source` etmeyin: `$`, boşluk, `#` ya da tırnak içeren bir şifreyi
kabuk Compose'dan farklı yorumlar.

**Backend ayarı.** Sunucu, port ve sanal host `appsettings.Development.json`'dadır. Kullanıcı adı ve
şifre sırdır ve user-secrets ile verilir. Backend `.env`'i okumaz; `.env`'deki değerleri buraya ayrıca
yazın:

```bash
cd src/AIHub.Api
dotnet user-secrets set "RabbitMq:UserName" "<.env'deki RABBITMQ_USER>"
dotnet user-secrets set "RabbitMq:Password" "<.env'deki RABBITMQ_PASSWORD>"
dotnet user-secrets remove "RabbitMq:Enabled"   # Spec 0019'dan kalan "true" artık gereksiz; "false" API'yi durdurur
```

- Ayar bölümü yoksa, `RabbitMq:Enabled` false ise ya da bir alan geçersizse (boş sunucu, 1–65535 dışında
  port, boş kullanıcı adı ya da şifre) API başlamaz. Hata mesajı "Log kabulü RabbitMQ gerektirir" der ve
  alanın adını söyler; şifreyi yazmaz.
- Aracı çalışmıyorsa API açılır; gönderimler 503 alır ve `/health` sağlıksız döner. Aracı geri gelince API
  yeniden başlatılmadan log kabul eder; tüketici kendisi yeniden bağlanır.
- Gönderim 2 sn içinde kuyruğa alınamazsa 503 döner (`Ingestion:PublishTimeout`).

**Toplu yazma ve kuyruk sınırı (Spec 0021).** Loglar kuyruktan partiler hâlinde okunur ve her parti tek bir
veritabanı işleminde yazılır. Ayarlar `Ingestion` bölümündedir ve hepsi isteğe bağlıdır:

| Ayar | Varsayılan | Anlamı |
|---|---|---|
| `Ingestion:BatchSize` | 200 | Bir partideki en fazla log |
| `Ingestion:BatchMaxWait` | `00:00:00.250` | Az log geldiğinde partinin ilk logundan sonra en çok bu kadar beklenir |
| `Ingestion:PrefetchCount` | 400 | Tüketicinin onaysız elinde tutabileceği mesaj; en az `BatchSize` olmalı |
| `Ingestion:MaxQueueLength` | 1000000 | Kuyrukta bekleyen log bu sayıya ulaşınca yeni gönderimler 503 alır |
| `Ingestion:QueueDepthCacheTtl` | `00:00:00.100` | Kuyruk derinliğinin önbellekte tutulma süresi; 0 her gönderimde okur |

- Sıfır ya da negatif bir değer (`QueueDepthCacheTtl` için yalnızca negatif), ya da `BatchSize`'dan küçük
  `PrefetchCount`, API'nin açılışını alanın adını söyleyen bir hatayla durdurur.
- Kuyruk sınıra ulaşınca API loga "Log kuyruğu üst sınıra ulaştı" yazar. Kuyruktaki loglar silinmez. Tüketici
  yazdıkça kuyruk sınırın altına iner ve gönderimler kendiliğinden yeniden kabul edilir. Kuyruk sınırın %95'inin
  altına inince "üst sınırın altına indi" satırı yazılır. Kuyruk sınırda gidip gelirse uyarı tekrar tekrar yazılmaz.
  Bu pay 20'den küçük sınırlarda bir mesajdan azdır; o sınırlarda uyarı her gidip gelişte yeniden yazılabilir.
- Sınır yaklaşıktır: en çok önbellek süresi (100 ms) ve derinlik okuma süresi içinde gelen gönderimler kadar
  aşılabilir. Okuma normalde 1 ms'nin altındadır, aracı yavaşken uzayabilir.
- Sınırı değiştirmek için `Ingestion:MaxQueueLength`'i (ör. `appsettings.Development.json`'da ya da
  `Ingestion__MaxQueueLength` ortam değişkeniyle) ayarlayıp API'yi yeniden başlatmak yeterlidir; kuyruğa
  dokunmak gerekmez.

**Kuyrukları izleme ve ölü mesajlar.** Yönetim arayüzünde *Queues and Streams* sekmesinde:
- `aihub.logs`: bekleyen loglar (*Ready*) ve tüketicide onay bekleyenler (*Unacked*).
- `aihub.logs.dead`: okunamayan ya da veritabanının kalıcı olarak reddettiği mesajlar. Sebep
  `x-aihub-reason` başlığındadır. Mesajı görmek için kuyruğu açıp *Get messages* bölümünde *Ack mode*
  olarak "Nack message requeue true" seçin; böylece mesaj kuyrukta kalır. Ölü mesajlar kendiliğinden
  yeniden işlenmez.
- Kuyruk ayarları değişirse ve API `PRECONDITION_FAILED` hatası loglarsa eski kuyruğu yönetim arayüzünden
  silin; API kuyruğu yeniden oluşturur. Silmeden önce içindeki mesajları kontrol edin.

**Redis'ten geçiş (Spec 0020).** Eski sürümde kabul edilip Redis Stream'de kalmış loglar varsa
`ConnectionStrings:Redis` user-secret'ını bir kez daha tutun: API açılışta bu logları veritabanına yazar
ve Redis'ten siler. Stream boşalınca API Redis'e bir daha bakmaz; log satırı
"Redis Stream boşaltması tamamlandı" der. Bundan sonra Redis bağlantı dizesini ve Redis container'ını
kaldırabilirsiniz (`dotnet user-secrets remove "ConnectionStrings:Redis"`). Redis'teki dead-letter
kayıtları (`aihub:logs:dead`) taşınmaz.

### 2. API (`http://localhost:5009`)

Bağlantı dizeleri, oturum token'ının imza anahtarı ve ilk yönetici hesabı sır sayılır.
`dotnet user-secrets` ile verilir (`docs/security.md`):

```bash
cd src/AIHub.Api
dotnet user-secrets set "ConnectionStrings:Postgres" "Host=localhost;Port=5432;Username=aihub;Password=aihub-dev;Database=aihub"
dotnet user-secrets set "Auth:TokenSigningKey" "$(openssl rand -base64 48)"
dotnet user-secrets set "Auth:BootstrapAdmin:UserName" "yonetici"
dotnet user-secrets set "Auth:BootstrapAdmin:DisplayName" "Yönetici"
dotnet user-secrets set "Auth:BootstrapAdmin:Password" "<en az 12 karakterlik bir şifre>"
dotnet run --launch-profile http
```

- **Açılış:**
  - Development ortamında migration'lar açılışta uygulanır.
  - Veritabanında hiç kullanıcı yoksa ilk yönetici hesabı bu ayarlardan oluşturulur. Kullanıcı varken
    bu ayarlar hiçbir şeyi değiştirmez.
  - Kullanıcı yokken ve ayar eksikken API, eksik ayarın adını söyleyerek başlamaz.
  - `Auth:TokenSigningKey` eksik ya da 32 bayttan kısaysa da API başlamaz.
- **İlk girişten sonra:**
  - Yönetici şifresini panelden ("Şifre değiştir") değiştirin.
  - `Auth:BootstrapAdmin:Password` ayarını silin:
    `dotnet user-secrets remove "Auth:BootstrapAdmin:Password"`.
- **İmza anahtarı:** Anahtar değişirse bütün açık oturumlar düşer; kullanıcılar yeniden giriş yapar.

### 3. Panel (`http://localhost:3000`)

```bash
cd web
npm ci
cp .env.example .env.local
```

`.env.local` içinde `SESSION_SECRET` değerini `openssl rand -base64 32` çıktısıyla değiştirin, sonra:

```bash
npm run dev -- -p 3000
```

Tarayıcıda `http://localhost:3000` adresini açın ve ilk yönetici hesabıyla giriş yapın. Yeni
kullanıcıları "Kullanıcılar" ekranından ekleyin.

"İzlenen uygulamalar" ekranı izleme, düzenleme, izlemeden çıkarma ve ekleme içindir. Uygulama,
başlık satırının sağındaki + ("Uygulama ekle") düğmesiyle açılan pencereden eklenir; panelde başka
ekleme yolu yoktur (Spec 0016; 0015'teki ayrı ekran kalktı). Kurallar (ServiceName tekliği, adres kuralları, 200
sınırı) backend'dedir; ekran alan hatalarını ve mesajları backend'den alır.

"Log kaynakları" ekranı (Spec 0017), AIHub'a API anahtarıyla log gönderen uygulamalar içindir:
- **Kaynak ekleme:** + ("Log kaynağı ekle") düğmesiyle açılan pencereye uygulamanın ServiceName'i
  girilir. Kaydedince uygulamaya özgü anahtar **bir kez** gösterilir. "Kopyala" ile alıp uygulamanın
  `X-Api-Key` başlığına girin. Pencere kapanınca anahtar bir daha gösterilemez; kaybolursa "Anahtarı
  yenile" ile yenisi alınır.
- **Yenileme ve iptal:** "Anahtarı yenile" yeni anahtar üretir ve eskisini hemen iptal eder. "Anahtarı
  iptal et" anahtarı kapatır. İkisinden sonra uygulama, yeni anahtar kendisine girilene kadar log
  gönderemez.
- **Kurallar:** `AIHub.Api` ve `AIHub.Panel` kaynak olamaz; bir ServiceName en fazla bir kez kaynak olur.
- **Anahtar artık yalnızca bu ekrandan üretilir.** Bu sürümden önce veritabanına elle eklenmiş
  anahtarlar, güncellemede listeye "Sistem" tarafından eklenmiş kaynak olarak aktarılır. Güncellemeden
  sonra elle eklenen bir anahtar çalışır ama listede görünmez (plan 0017 risk 3). Aynı ad ekrandan
  kaynak olarak eklenirse o elle eklenmiş anahtar uyarısız iptal olur; uygulamaya yeni anahtarı girin.
- **Bağlantı kaydı ve son log alınma (Spec 0018):**
  - Bir anahtarla ilk log kabul edilince Loglar ekranına `AIHub.Api` adına, `Info` seviyesinde "<ServiceName>
    uygulaması API anahtarıyla bağlandı." kaydı düşer. Aynı anahtarla sonraki loglar kayıt üretmez; yenilenen
    anahtarın ilk kullanımı yeni kayıt üretir.
  - Kartta "Son log alınma" o kaynağın en son kabul edilen logunun zamanını dakika hassasiyetinde gösterir. Hiç log
    gelmediyse "Henüz log gelmedi" yazar. Değer en fazla 1 dakika geriden gelir; ekran kendiliğinden yenilenmez.
  - Güncellemeden önce log göndermiş uygulamalar için geriye dönük kayıt yazılmaz; son log alınma mevcut loglardan
    doldurulur.

Girişten sonra ve kök adreste **Dashboard** açılır (Spec 0006): son 24 saatin önem derecesi
sayıları, en çok hata üreten servisler, en sık exception türleri ve izlenen uygulamaların durumu.
Her sayı, aynı pencere ve filtrelerle log listesini açar. Veri ekran açılırken bir kez yüklenir;
"Yenile" yeniden yükler.

"Zaman penceresi" listesinden (Spec 0011) son 24/48 saat, 1/2 hafta, 1/3/6 ay ya da 1 yıl seçilir;
"Tarih aralığı seç" ile iki gün arası (en fazla 365 gün, yerel saate göre) seçilir. Seçim adreste
durur: yenileme, paylaşma ve geri tuşu aynı pencereyi getirir. Trend, sayılar ve "Son hatalar" /
"Son uyarılar" (en yeni 10 kayıt) seçilen pencereyi gösterir; izlenen uygulamalar anlık durumdur.
Log listesi en fazla 365 günlük aralığı kabul eder.

### Örnek veri (yalnızca geliştirme)

Boş bir yerel ortamda dashboard'u ve log listesini dolu görmek için, API'nin kullandığı
veritabanına örnek kayıtlar yükleyin (repo kökünden, API çalışırken ya da değilken):

```bash
dotnet run --project tools/AIHub.DemoSeed -- --environment Development
```

- Araç API ile aynı user-secrets'ı (`ConnectionStrings:Postgres`) okur; RabbitMQ ayarı istemez (Spec 0020);
  API anahtarı gerekmez.
- 6 `demo-` servisinden, dört derecede, bir kısmı exception'lı 480 kayıt ekler. Alınma zamanları
  son 24 saate yayılır. Kayıtlar gerçek kayıtlarla aynı doğrulama ve maskeleme kurallarından geçer.
- Her çalıştırma yeni kayıt ekler; mevcut veriyi silmez. İzlenen uygulama eklemez.
- İki koşulun ikisi de sağlanmazsa hiçbir kayıt yazmadan çıkış kodu 2 ile durur:
  - Ortam `Development` olmalı ve açıkça verilmeli (`--environment Development`). Ortam belirtilmezse
    .NET varsayılanı Production'dır.
  - PostgreSQL sunucusu yerel olmalı (`localhost`, `127.0.0.1` ya da `::1`).

Uygulamaların sağlığını "İzlenen uygulamalar" ekranından takip edin (Spec 0005). Her uygulama için
bir ServiceName ve bir sağlık adresi (`http://…/health`) girin. API, adresi 10 saniyede bir dener
(Spec 0012). Art arda 3 başarısız denemede uygulama Down olur ve panelin her ekranında uyarı görünür.
Ekran iki bölümdür: solda (2/3) Ayakta ve durumu bilinmeyenler, sağda (1/3) Down olanlar; telefonda Down
üsttedir. Bölümlerin üstündeki "Durum dağılımı" halka grafiği kaç uygulamanın Ayakta, Down ve
Bilinmiyor olduğunu sayı ve yüzdeyle gösterir (Spec 0013). Her durumun simgesi vardır ve ekran, grafik
dahil, sayfa yenilenmeden 10 saniyede bir güncellenir. Ek bir
ayar gerekmez; API'nin izlenen adreslere ağ erişimi olmalıdır.

### Giriş hatalarını teşhis etme

Giriş başarısız olursa kullanıcı yalnızca genel bir mesaj görür:
- **"Kullanıcı adı veya şifre hatalı."**
  - Neden bilerek söylenmez: yanlış şifre, var olmayan kullanıcı, pasif ve kilitli hesap aynı
    mesajı alır.
  - Art arda 5 yanlış denemeden sonra hesap 15 dakika kilitlenir.
- **"Giriş şu anda yapılamıyor."** Panel backend'e ulaşamadı. Nedeni, paneli çalıştırdığınız
  terminalde `Giriş hatası (giris)` ile başlayan satırdadır. Bu satır kullanıcı adı, şifre ya da
  token içermez.

| Terminaldeki satır | Neden | Çözüm |
|---|---|---|
| `API_BASE_URL tanımlı değil` | `.env.local` yok veya eksik | 3. adım |
| `fetch failed` | API çalışmıyor ya da `API_BASE_URL` yanlış | 2. adım; API 5009'da mı? |
| `SESSION_SECRET en az 32 karakter olmalıdır` | `.env.local`'da `SESSION_SECRET` yok ya da kısa | 3. adım |

### Temizlik

```bash
docker rm -f aihub-dev-pg aihub-dev-redis
```
