import React, { useState } from 'react';
import { Carregando, Icone } from '@seap/components/ui';
import { hojeIso } from '@seap/lib/formato';
import { useDados } from '@seap/lib/useDados';

export const SEMANA_CURTA = ['Dom', 'Seg', 'Ter', 'Qua', 'Qui', 'Sex', 'Sáb'];
const MESES = ['janeiro', 'fevereiro', 'março', 'abril', 'maio', 'junho', 'julho', 'agosto', 'setembro', 'outubro', 'novembro', 'dezembro'];

export const mesAtual = () => hojeIso().slice(0, 7);
export const somarMes = (m, n) => { const [a, b] = m.split('-').map(Number); const d = new Date(a, b - 1 + n, 1); return `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, '0')}`; };
export const nomeMes = (m) => { const [a, b] = m.split('-').map(Number); return `${MESES[b - 1]} de ${a}`; };
const primeiroNome = (n) => (n || '').trim().split(/\s+/)[0];

/** Semanas (domingo a sábado) do mês, com null nos dias de fora. */
export function semanasDoMes(dias) {
  if (!dias?.length) return [];
  const brancos = new Date(`${dias[0].data}T12:00:00`).getDay();
  const celulas = [...Array(brancos).fill(null), ...dias];
  while (celulas.length % 7) celulas.push(null);
  const semanas = [];
  for (let i = 0; i < celulas.length; i += 7) semanas.push(celulas.slice(i, i + 7));
  return semanas;
}

/**
 * Informativo dos plantonistas da Central: calendário do mês com a equipe de serviço (rodízio A–D) e o plantonista
 * de sobreaviso de cada dia; fim de semana em vermelho, hoje em destaque. Serve ao portal e à Central.
 */
export function CalendarioPlantao({ url, urlImpressao }) {
  const [mes, setMes] = useState(mesAtual());
  const { dados, carregando, erro } = useDados(url, { mes: `${mes}-01` });
  const hoje = hojeIso();
  const deHoje = dados?.dias.find((d) => d.data === hoje);
  return (
    <section className="cartao p-padding-card">
      <div className="flex flex-wrap items-center justify-between gap-2 mb-3">
        <div>
          <p className="rotulo">Informativo dos plantonistas da Central</p>
          <p className="font-body-lg text-body-lg font-semibold capitalize">{nomeMes(mes)}</p>
        </div>
        <div className="flex items-center gap-1">
          <button type="button" className="btn-icone" aria-label="Mês anterior" onClick={() => setMes(somarMes(mes, -1))}><Icone nome="chevron_left" /></button>
          <button type="button" className="btn-icone" aria-label="Próximo mês" onClick={() => setMes(somarMes(mes, 1))}><Icone nome="chevron_right" /></button>
          {urlImpressao && <a className="btn-icone" aria-label="Imprimir ou salvar em PDF" title="Imprimir ou salvar em PDF" href={`${urlImpressao}?mes=${mes}-01`} target="_blank" rel="noreferrer"><Icone nome="print" /></a>}
        </div>
      </div>
      {deHoje && (
        <p className="font-body-md text-body-md mb-3">Hoje: equipe <strong>{deHoje.equipe || '—'}</strong>{deHoje.responsavel ? <> · plantonista <strong>{deHoje.responsavel}</strong>{deHoje.telefone && <> · <a className="text-primary font-semibold" href={`tel:${deHoje.telefone.replace(/\D/g, '')}`}>{deHoje.telefone}</a></>}</> : ' · plantonista não informado'}</p>
      )}
      {carregando && !dados ? <Carregando /> : !dados ? <p className="text-error">{erro}</p> : (
        <>
          <div className="grid grid-cols-7 gap-1 text-center">
            {SEMANA_CURTA.map((s, i) => <div key={s} className={`font-label-md text-label-md font-semibold ${i === 0 || i === 6 ? 'text-error' : 'text-on-surface-variant'}`}>{s}</div>)}
            {semanasDoMes(dados.dias).flat().map((d, i) => d === null ? <div key={`v${i}`} /> : (
              <div key={d.data} title={d.responsavel ? `${d.responsavel}${d.telefone ? ` · ${d.telefone}` : ''}` : 'Plantonista não informado'}
                className={`rounded border p-1 min-h-[56px] flex flex-col items-center leading-tight ${d.data === hoje ? 'border-primary border-2 bg-primary/5' : 'border-outline-variant'}`}>
                <span className={`font-semibold ${d.fimDeSemana ? 'text-error' : ''}`}>{Number(d.data.slice(8))}</span>
                {d.equipe && <span className="font-label-md text-label-md text-on-surface-variant">Eq. {d.equipe}</span>}
                <span className="font-label-md text-label-md truncate max-w-full">{primeiroNome(d.responsavel)}</span>
              </div>
            ))}
          </div>
          {dados.plantonistas.length > 0 && (
            <ul className="mt-3 flex flex-wrap gap-x-4 gap-y-1 font-body-md text-body-md">
              {dados.plantonistas.map((p) => <li key={p.responsavel}><strong>{p.responsavel}</strong>{p.telefone && <> · <a className="text-primary" href={`tel:${p.telefone.replace(/\D/g, '')}`}>{p.telefone}</a></>}</li>)}
            </ul>
          )}
        </>
      )}
    </section>
  );
}
