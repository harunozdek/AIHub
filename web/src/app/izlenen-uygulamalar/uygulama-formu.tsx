"use client";

import { startTransition, useActionState } from "react";
import { uygulamaDuzenleAction, type AppFormState } from "./actions";

const inputClass = "mt-1 w-full rounded border border-zinc-400 bg-white px-2 py-1.5 dark:border-zinc-600 dark:bg-zinc-900";

type Props = {
  mode: "edit";
  id: string;
  serviceName: string;
  healthUrl: string;
  onDone: () => void;
  /** Spec 0012, CB-6: satır yeniden kurulunca (bölüm değişimi) girilen değer ve son hata geri gelir. */
  taslak?: string;
  baslangicDurumu?: AppFormState;
  onTaslak?: (taslak: string) => void;
  onDurum?: (durum: AppFormState) => void;
  /** Review 1 F-6: imleç konumu da satırın dışında tutulur. */
  onSecim?: (secim: [number, number]) => void;
};

/**
 * "Düzenle" formu (Spec 0005, User experience): alan yanında doğrulama hataları, kaydediliyor ve başarılı durumları.
 * Yalnızca adres değişir. Formun taslağı ve son hatası satırın dışında tutulur (Spec 0012, CB-6).
 *
 * "Uygulama ekle" formu bu ekrandan kalktı (Spec 0014, CB-1); ekleme "Uygulama ekle" ekranındadır (Spec 0015). Bu bileşen
 * ekleme action'ını içe aktarmaz, böylece bu ekranda görünmeyen ama çağrılabilen bir ekleme yolu da olmaz (E-2).
 */
export function UygulamaFormu(props: Props) {
  const edit = props.mode === "edit";
  // Düzenlemenin sonucu işlemin kendisinde satıra bildirilir: kaydedilince form açıkça kapanır (review 5, N5-1),
  // hata satırın işine yazılır. Bir effect'e bırakılmaz: kayıt uygulamayı başka bölüme taşıyınca bu form effect
  // koşmadan kalkar ve form yeni bölümde açık kalırdı (0012 Review 1 F-2); effect her çizimde yeniden de koşuyordu
  // (F-1). Bildirim bir transition'dır: await'ten sonra yapılan güncelleme kendiliğinden transition sayılmaz ve
  // sunucunun yeni verisinden önce işlenirdi; form, uygulama eski adresiyle eski bölümdeyken kapanıyordu (Review 2
  // B-1). Transition olarak, süren işlemle aynı commit'e düşer.
  const [state, action, pending] = useActionState<AppFormState, FormData>(
    async (onceki, form) => {
      const sonuc = await uygulamaDuzenleAction(onceki, form);
      startTransition(() => {
        if (sonuc.saved) props.onDone();
        else props.onDurum?.(sonuc);
      });
      return sonuc;
    },
    props.baslangicDurumu || {},
  );
  const prefix = `duzenle-${props.id}`;
  const fields = [{ name: "healthUrl", label: "Sağlık adresi", hint: "http:// ya da https:// ile başlayan tam adres." }];

  return (
    <form action={action} aria-label={`${props.serviceName}: sağlık adresini düzenle`} className="grid gap-2">
      <input type="hidden" name="id" value={props.id} />
      {fields.map((field) => {
        const id = `${prefix}-${field.name}`;
        const error = state.errors?.[field.name]?.[0];
        return (
          <div key={field.name}>
            <label htmlFor={id} className="block text-sm font-medium">{field.label}</label>
            <input
              id={id}
              name={field.name}
              type="text"
              autoComplete="off"
              required
              defaultValue={edit && field.name === "healthUrl" ? (props.taslak ?? props.healthUrl) : undefined}
              onChange={edit && field.name === "healthUrl" ? (e) => props.onTaslak?.(e.target.value) : undefined}
              onSelect={
                edit && field.name === "healthUrl"
                  ? (e) => props.onSecim?.([e.currentTarget.selectionStart ?? 0, e.currentTarget.selectionEnd ?? 0])
                  : undefined
              }
              aria-invalid={error ? true : undefined}
              aria-describedby={[`${id}-ipucu`, error ? `${id}-hata` : null].filter(Boolean).join(" ")}
              className={inputClass}
            />
            <p id={`${id}-ipucu`} className="mt-1 text-xs text-zinc-600 dark:text-zinc-400">{field.hint}</p>
            {error && <p id={`${id}-hata`} className="mt-1 text-sm text-red-700 dark:text-red-300">{error}</p>}
          </div>
        );
      })}
      <div className="flex gap-2">
        <button id={`${prefix}-kaydet`} type="submit" disabled={pending} className="rounded bg-blue-700 px-4 py-2 text-sm text-white hover:bg-blue-800 disabled:opacity-60">
          {pending ? "Kaydediliyor…" : "Kaydet"}
        </button>
        <button id={`${prefix}-vazgec`} type="button" onClick={props.onDone} className="rounded border border-zinc-300 px-3 py-2 text-sm hover:bg-zinc-100 dark:border-zinc-700 dark:hover:bg-zinc-800">
          Vazgeç
        </button>
      </div>
      <div aria-live="polite">
        {state.message && <p role="alert" className="text-sm text-red-700 dark:text-red-300">{state.message}</p>}
      </div>
    </form>
  );
}
