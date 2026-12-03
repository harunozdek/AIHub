# ADR 0004 — Log ingestion kuyruğu Redis Stream'den RabbitMQ'ya taşınır

- Status: Accepted
- Date: 2026-12-03

## Context
Spec 0001'den beri kabul edilen loglar Redis Stream'e yazılıyor. Bir `BackgroundService` tüketici grubuyla
stream'den okuyup PostgreSQL'e yazıyor ve onayı (XACK) yazım bittikten sonra veriyor. Kayıpsızlık, bekleyen
listenin yeniden okunmasına ve idempotent yazıma (`ON CONFLICT (id) DO NOTHING`) dayanıyor.

Spec 0019 RabbitMQ'yu yalnızca altyapı olarak ekledi ve kuyruğun taşınmasının ayrı bir ADR gerektirdiğini
yazdı (0019 C-1). Ekip, aynı anda çok sayıda log gönderen üçüncü taraf uygulamalar için kuyruk olarak
RabbitMQ'yu seçti (Spec 0020 C-1). Toplu işlemle yazma ve kuyruk üst sınırı bunun üzerine Spec 0021'de
kurulacak.

Kısıtlar:
- Spec 0001 R-7: kabul edilmiş log kaybolmaz.
- Spec 0001 R-8: kuyruğa alınamayan gönderim 503 alır.
- Tek düğümlü yerel geliştirme ortamı; üretim yok (Spec 0019).

## Decision
Kabul edilen loglar RabbitMQ'daki kalıcı (durable) bir klasik kuyruğa, kalıcı mesaj olarak ve publisher
confirm ile yazılır. Gönderim ancak aracı onayladıktan sonra kabul edilir. Bir tüketici, el ile onayla ve
sınırlı prefetch ile okur. Onay (ack) yalnızca veritabanı yazımından sonra verilir. Bozuk mesajlar açıkça ayrı
bir kalıcı ölü mesaj kuyruğuna yayımlanıp ondan sonra onaylanır. Redis, geçiş sürümünde yalnızca bekleyen
stream girdilerini boşaltmak için kalır ve `/health`'ten çıkar.

## Consequences
- **Kazanılanlar:**
  - Ekip mesajlaşma için tek bir aracı standartlaştırır.
  - Yönetim arayüzünde kuyruk derinliği, oranlar ve ölü mesajlar görünür.
  - Prefetch ve ack modeli Spec 0021'deki toplu yazmaya doğrudan uyar.
  - Kuyruk üst sınırı aracının kendi özelliğiyle (`x-max-length` + `reject-publish`) kurulabilir.
- **Bedeller:**
  - RabbitMQ log kabulü için zorunlu bir bağımlılık olur: yerel geliştirmede aracı çalışmadan log kabul
    edilmez, ayar olmadan backend açılmaz.
  - Spec 0019'un "isteğe bağlı RabbitMQ" davranışı geçersizleşir.
  - Publisher confirm her kabule bir aracı gidiş dönüşü ekler.
  - Geçiş sürümünde iki kuyruk teknolojisi birden yaşar (Redis yalnızca boşaltma için).
  - Test altyapısı ve e2e için bir konteyner daha gerekir.
- Teslim en az bir kez yapılır; tekrar, idempotent yazımla (log kimliği) tek kayda iner. Yazım sırası
  garanti edilmez.

## Alternatives considered
- **Redis Stream'de kalmak:** Kuyruklama zaten kayıpsız çalışıyordu ve toplu yazma Redis üzerinde de
  yapılabilirdi. Ekip RabbitMQ'yu standart aracı olarak seçtiği için kaybetti (0020 C-1).
- **Quorum kuyruğu:** Çoğaltma için önerilen tür. RabbitMQ 4'te varsayılan teslim sınırı (delivery-limit 20)
  vardır: veritabanı uzun süre kapalıyken yeniden teslim edilen mesajlar sınır aşılınca düşer ya da ölü
  mesaja gider. Bu Spec 0001 R-7'yi zorlar. Tek düğümde çoğaltmanın kazancı da yoktur. Kümeleme gündeme
  gelince yeniden değerlendirilir.
- **Aracının ölü mesaj değişimi (DLX, `reject(requeue:false)`):** Klasik kuyrukta ölü mesaj aktarımı en
  çok bir kez yapılır; aracı aktarım sırasında çökerse mesaj kaybolabilir. Açık yayın + confirm + ack
  sırası bu riski taşımaz ve ret sebebini başlıkta taşır.
- **RabbitMQ erişilemezken Redis'e geri düşmek:** Reddedildi (0020 clarify). İki kuyruğun tüketilmesi,
  sıralama ve tekrar sorunları getirir.

## Revisit triggers
- Birden çok AIHub örneği ya da RabbitMQ kümesi (quorum kuyruğu ve teslim sınırı yeniden ele alınır).
- Spec 0021'in ölçümünde publisher confirm gecikmesinin 1.000 log/sn hedefini engellemesi.
- Ölü mesaj kuyruğunun düzenli büyümesi: yeniden işleme aracı gerekir.
