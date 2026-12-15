import React, { useEffect } from 'react';
import { Navigate, useSearchParams } from 'react-router-dom';
import { sessaoValida } from '@seap/api';
import { Carregando, Icone } from '@seap/components/ui';
import { fmtDataHora } from '@seap/lib/formato';
import { useDados } from '@seap/lib/useDados';
import { SEMANA_CURTA, mesAtual, nomeMes, semanasDoMes } from '../lib/informativo';

const celula = 'border border-[#999] align-top p-1.5 h-[22mm]';

/** Informativo mensal dos plantonistas da Central, para imprimir ou salvar em PDF. Portal e Central. */
export default function InformativoImpressao({ portal = false }) {
  const [params] = useSearchParams();
  const mesIso = params.get('mes') || `${mesAtual()}-01`;
  const { dados, carregando, erro } = useDados(portal ? '/api/portal/informativo' : '/api/sobreaviso/informativo', { mes: mesIso });
  const mes = mesIso.slice(0, 7);
  useEffect(() => { document.title = `Informativo plantonistas ${mes.split('-').reverse().join('-')}`; }, [mes]);
  if (!sessaoValida()) return <Navigate to="/" replace />;
  if (carregando && !dados) return <Carregando />;
  if (!dados) return <p className="p-8">{erro}</p>;

  return (
    <div className="bg-white text-black min-h-screen p-6 print:p-0 text-[12px] leading-snug">
      <style>{'@page { size: A4 landscape; margin: 10mm; } @media print { .nao-imprimir { display: none !important; } }'}</style>
      <div className="nao-imprimir flex gap-2 mb-4">
        <button type="button" className="btn-primario" onClick={() => window.print()}><Icone nome="print" /> Imprimir ou salvar em PDF</button>
        <button type="button" className="btn-secundario" onClick={() => window.close()}>Fechar</button>
      </div>
      <header className="flex items-center gap-3 border-b-2 border-black pb-2 mb-3">
        <img src="/brasao-policia-penal-pe.png" alt="" className="w-12" />
        <div>
          <p className="font-bold text-[14px]">SEAP · Central de Custódia · Informativo</p>
          <p className="font-bold text-[16px] uppercase">Plantonistas · {nomeMes(mes)}</p>
        </div>
      </header>
      <table className="w-full border-collapse table-fixed">
        <thead>
          <tr className="bg-[#e6e6e6]">{SEMANA_CURTA.map((s, i) => <th key={s} className={`border border-[#999] py-1 ${i === 0 || i === 6 ? 'text-[#c00]' : ''}`}>{s}</th>)}</tr>
        </thead>
        <tbody>
          {semanasDoMes(dados.dias).map((sem, i) => (
            <tr key={i} className="break-inside-avoid">
              {sem.map((d, j) => d === null ? <td key={j} className={`${celula} bg-[#f5f5f5]`} /> : (
                <td key={d.data} className={celula}>
                  <div className="flex justify-between">
                    <span className={`font-bold text-[14px] ${d.fimDeSemana ? 'text-[#c00]' : ''}`}>{Number(d.data.slice(8))}</span>
                    {d.equipe && <span className="font-bold">{d.equipe}</span>}
                  </div>
                  <p className="mt-1 break-words">{d.responsavel || '—'}</p>
                </td>
              ))}
            </tr>
          ))}
        </tbody>
      </table>
      {dados.plantonistas.length > 0 && (
        <section className="mt-3">
          <p className="font-bold">Plantonistas</p>
          <ol className="list-decimal pl-5">
            {dados.plantonistas.map((p) => <li key={p.responsavel}>{p.responsavel}{p.telefone ? ` · ${p.telefone}` : ''}</li>)}
          </ol>
        </section>
      )}
      <p className="mt-2 text-[#555]">A letra no canto de cada dia é a equipe de serviço da Central (rodízio A–D). Fins de semana em vermelho.</p>
      <footer className="mt-2 text-[#555] text-[10px]">Gerado em {fmtDataHora(dados.geradoEm)}.</footer>
    </div>
  );
}
