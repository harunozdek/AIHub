"use client";

import { useActionState, useEffect, useEffectEvent, useRef, useState } from "react";
import { ModalPencere, PencereBasligi } from "@/components/modal-pencere";
import { uygulamaEkleAction, type EklemeState } from "./actions";

const inputClass = "mt-1 w-full rounded border border-zinc-400 bg-white px-2 py-1.5 dark:border-zinc-600 dark:bg-zinc-900";
const ikincil = "rounded border border-zinc-300 px-4 py-2 text-sm hover:bg-zinc-100 dark:border-zinc-700 dark:hover:bg-zinc-800";

const fields = [
  { name: "serviceName", label: "ServiceName", hint: "Log kayıtlarındaki ServiceName ile aynı yazılır." },
  { name: "healthUrl", label: "Sağlık adresi", hint: "http:// ya da https:// ile başlayan tam adres." },
] as const;

/**
 * "İzlenen uygulamalar" ekranının başlık satırındaki + düğmesi ve açtığı "Uygulama ekle" penceresi (Spec 0016, CB-2–CB-5).
 * Panelde tek ekleme yolu budur. Modal kabuk (Esc, Tab döngüsü, dışarı tıklamanın kapatmaması) ortak `ModalPencere`'dir
 * (plan 0017 adım 5). Bütün kapanışlar `close` olayından geçer: içerik kaldırılır (girilenler atılır) ve odak + düğmesine
 * döner. Başarı mesajı başlık satırında, +
 * düğmesinin solundadır; süreyle kaybolmaz, pencere yeniden açılınca kalkar (E-1). Bileşen liste ve yoklamanın dışında
 * durduğundan 10 sn'lik güncelleme açık pencereye dokunmaz (E-3).
 */
export function EklemePenceresi() {
  const pencereRef = useRef<HTMLDialogElement>(null);
  const artiRef = useRef<HTMLButtonElement>(null);
  const [acik, setAcik] = useState(false);
  const [mesaj, setMesaj] = useState("");
  const [kaydediliyor, setKaydediliyor] = useState(false);
  // Her açılışın numarası: bir gönderimin sonucu yalnızca kendi açılışına uygulanır (review 2 N-2).
  const [acilisNo, setAcilisNo] = useState(0);
  const sonAcilis = useRef(0);
  useEffect(() => {
    sonAcilis.current = acilisNo;
  }, [acilisNo]);

  function ac() {
    setMesaj("");
    setAcilisNo((n) => n + 1);
    setAcik(true);
  }

  function kapat() {
    pencereRef.current?.close();
  }

  function kapandi() {
    setAcik(false);
    setKaydediliyor(false);
    artiRef.current?.focus();
  }

  /**
   * Başarı bildirimi pencere içeriğinden bağımsızdır: içerik kapanınca kalksa da gönderim sürer ve sonucu buraya gelir;
   * pencere bir şekilde kapanmışsa da mesaj görünür (review 1 F-1). Gönderim sürerken pencere zorla kapanıp yeniden
   * açıldıysa eski gönderimin sonucu yeni pencereyi kapatmaz ve girilenleri silmez; yeni pencere açıkken mesaj da
   * gösterilmez (E-1, E-3; review 2 N-2).
   */
  function kaydedildi(ad: string, gonderimAcilisi: number) {
    if (gonderimAcilisi !== sonAcilis.current && pencereRef.current?.open) return;
    setMesaj(`${ad} izlemeye alındı.`);
    kapat();
  }

  return (
    // Bileşenin öğeleri başlık satırının öğeleridir (`contents`): geniş ekranda mesaj + düğmesinin solunda; dar ekranda
    // (md altı) başlık ile + düğmesi ilk satırda kalır, mesaj başlık satırının içinde alt satıra iner ki başlık sıkışmasın
    // (review 1 F-2).
    <div className="contents">
      <p aria-live="polite" className="order-last min-w-0 basis-full text-sm break-words text-green-800 md:order-none md:flex-1 md:basis-0 md:text-right dark:text-green-300">
        {mesaj && <span>{mesaj}</span>}
      </p>
      <button
        ref={artiRef}
        type="button"
        onClick={ac}
        aria-label="Uygulama ekle"
        title="Uygulama ekle"
        className="inline-flex h-10 w-10 shrink-0 items-center justify-center rounded border border-zinc-300 hover:bg-zinc-100 dark:border-zinc-700 dark:hover:bg-zinc-800"
      >
        <svg aria-hidden="true" viewBox="0 0 24 24" className="h-5 w-5" fill="none" stroke="currentColor" strokeWidth="2" strokeLinecap="round">
          <path d="M12 5v14M5 12h14" />
        </svg>
      </button>
      {/* Pencerenin içeriği yalnızca açıkken çizilir: kapalıyken ekranda (gizli de olsa) form ya da alan yoktur (CB-2) ve
          her açılış boş bir formla başlar (CB-3). Açılınca odak ServiceName'e gider. */}
      <ModalPencere pencereRef={pencereRef} acik={acik} baslikId="ekle-baslik" ilkOdak="#ekle-serviceName" kilitli={kaydediliyor} onKapandi={kapandi}>
        <PencereBasligi id="ekle-baslik" baslik="Uygulama ekle" onKapat={kapat} kapatKilitli={kaydediliyor} />
        <EklemeFormu acilisNo={acilisNo} onKaydedildi={kaydedildi} onVazgec={kapat} onKaydediliyor={setKaydediliyor} />
      </ModalPencere>
    </div>
  );
}

/**
 * Penceredeki form (Spec 0016, CB-4, CB-5). Her açılışta yeniden kurulur. Reddedilen kayıtta değerler alanlarda kalır
 * (`key` + `defaultValue`; plan 0016 risk 5), odak ilk hatalı alana, alan hatası yoksa ServiceName'e gider; genel mesaj
 * her sonuçta yeniden kurulur ki aynı mesaj yeniden duyurulsun. Başarı, gönderimin kendisinde üst bileşene bildirilir:
 * içerik kalksa da bildirim kaybolmaz (review 1 F-1). Kayıt sürerken "Vazgeç" devre dışıdır ve durum üst bileşene
 * bildirilir (× ve Esc için).
 */
function EklemeFormu({
  acilisNo,
  onKaydedildi,
  onVazgec,
  onKaydediliyor,
}: {
  acilisNo: number;
  onKaydedildi: (ad: string, gonderimAcilisi: number) => void;
  onVazgec: () => void;
  onKaydediliyor: (kaydediliyor: boolean) => void;
}) {
  const [state, action, pending] = useActionState<EklemeState, FormData>(async (onceki, form) => {
    const sonuc = await uygulamaEkleAction(onceki, form);
    if (sonuc.saved) onKaydedildi(sonuc.saved, acilisNo);
    return sonuc;
  }, { deneme: 0 });
  const formRef = useRef<HTMLFormElement>(null);
  const durumBildir = useEffectEvent(onKaydediliyor);

  useEffect(() => {
    durumBildir(pending);
  }, [pending]);

  useEffect(() => {
    if (state.deneme === 0 || state.saved) return;
    const form = formRef.current;
    const hedef = form?.querySelector<HTMLInputElement>("input[aria-invalid=true]") ?? form?.querySelector<HTMLInputElement>("#ekle-serviceName");
    hedef?.focus();
  }, [state]);

  return (
    <form ref={formRef} action={action} aria-label="Uygulama ekle" className="grid gap-4">
      {fields.map((field) => {
        const id = `ekle-${field.name}`;
        const error = state.errors?.[field.name]?.[0];
        return (
          <div key={field.name} className="min-w-0">
            <label htmlFor={id} className="block text-sm font-medium">{field.label}</label>
            <input
              key={`${field.name}-${state.deneme}`}
              id={id}
              name={field.name}
              type="text"
              autoComplete="off"
              required
              defaultValue={state.values?.[field.name] ?? ""}
              aria-invalid={error ? true : undefined}
              aria-describedby={[`${id}-ipucu`, error ? `${id}-hata` : null].filter(Boolean).join(" ")}
              className={inputClass}
            />
            <p id={`${id}-ipucu`} className="mt-1 text-xs text-zinc-600 dark:text-zinc-400">{field.hint}</p>
            {error && <p id={`${id}-hata`} className="mt-1 text-sm text-red-700 dark:text-red-300">{error}</p>}
          </div>
        );
      })}
      <div aria-live="polite">
        {state.message && <p key={state.deneme} role="alert" className="text-sm text-red-700 dark:text-red-300">{state.message}</p>}
      </div>
      <div className="flex flex-wrap justify-end gap-2">
        <button type="button" onClick={onVazgec} disabled={pending} className={`${ikincil} disabled:opacity-60`}>Vazgeç</button>
        <button type="submit" disabled={pending} className="rounded bg-blue-700 px-4 py-2 text-sm text-white hover:bg-blue-800 disabled:opacity-60">
          {pending ? "Kaydediliyor…" : "Kaydet"}
        </button>
      </div>
    </form>
  );
}
