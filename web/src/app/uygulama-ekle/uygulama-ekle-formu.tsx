"use client";

import Link from "next/link";
import { useActionState, useEffect, useRef } from "react";
import { uygulamaEkleAction, type EklemeState } from "./actions";

const inputClass = "mt-1 w-full rounded border border-zinc-400 bg-white px-2 py-1.5 dark:border-zinc-600 dark:bg-zinc-900";

const fields = [
  { name: "serviceName", label: "ServiceName", hint: "Log kayıtlarındaki ServiceName ile aynı yazılır." },
  { name: "healthUrl", label: "Sağlık adresi", hint: "http:// ya da https:// ile başlayan tam adres." },
] as const;

/**
 * "Uygulama ekle" formu (Spec 0015, CB-1–CB-4): alan yanında doğrulama hataları, aynı ServiceName, 200 sınırı ve genel
 * hata mesajı; kaydediliyor ve başarılı durumları. Reddedilen eklemede girilen değerler kalır, başarıda alanlar boşalır
 * (E-2). Odak yalnızca bir gönderimin sonucu gelince taşınır: başarıda ServiceName'e, alan hatasında ilk hatalı alana,
 * genel mesajda ServiceName'e (E-3; plan 0015 risk 3).
 */
export function UygulamaEkleFormu() {
  const [state, action, pending] = useActionState<EklemeState, FormData>(uygulamaEkleAction, { deneme: 0 });
  const formRef = useRef<HTMLFormElement>(null);

  useEffect(() => {
    if (state.deneme === 0) return;
    const form = formRef.current;
    const hedef =
      form?.querySelector<HTMLInputElement>("input[aria-invalid=true]") ?? form?.querySelector<HTMLInputElement>("#ekle-serviceName");
    hedef?.focus();
  }, [state]);

  return (
    <form
      ref={formRef}
      action={action}
      aria-label="Uygulama ekle"
      className="grid gap-4 rounded border border-zinc-200 p-4 md:grid-cols-[1fr_2fr_auto] md:items-start dark:border-zinc-800"
    >
      {fields.map((field) => {
        const id = `ekle-${field.name}`;
        const error = state.errors?.[field.name]?.[0];
        return (
          <div key={field.name} className="min-w-0">
            <label htmlFor={id} className="block text-sm font-medium">{field.label}</label>
            <input
              // Her sonuçta yeniden kurulur: başarıda boş, reddedilende girilen değerle (plan 0015 risk 2).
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
      <div className="md:mt-6">
        <button type="submit" disabled={pending} className="rounded bg-blue-700 px-4 py-2 text-sm text-white hover:bg-blue-800 disabled:opacity-60">
          {pending ? "Kaydediliyor…" : "Uygulama ekle"}
        </button>
      </div>
      <div aria-live="polite" className="md:col-span-3">
        {state.saved && (
          <p className="text-sm text-green-800 dark:text-green-300">
            <span>{state.saved} izlemeye alındı.</span>{" "}
            <Link href="/izlenen-uygulamalar" className="underline hover:no-underline">İzlenen uygulamalar</Link>
          </p>
        )}
        {/* Her sonuçta yeniden kurulur: aynı mesaj arka arkaya gelse de yeniden duyurulur (review 1, F-3; CB-4). */}
        {state.message && <p key={state.deneme} role="alert" className="text-sm text-red-700 dark:text-red-300">{state.message}</p>}
      </div>
    </form>
  );
}
