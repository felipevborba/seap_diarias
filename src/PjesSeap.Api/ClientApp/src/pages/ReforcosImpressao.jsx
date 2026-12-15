import React, { useEffect } from 'react';
import { Navigate, useSearchParams } from 'react-router-dom';
import { sessaoValida } from '@seap/api';
import { Carregando, Icone } from '@seap/components/ui';
import { fmtData, fmtDataHora } from '@seap/lib/formato';
import { useDados } from '@seap/lib/useDados';
import { rotuloTipoReforco, rotuloTurno } from '../lib/custodia';

const celula = 'border border-[#999] px-1.5 py-1';

/**
 * Relatório de reforços de um período, para imprimir ou salvar em PDF (o navegador gera o arquivo). Supervisor: a
 * sua unidade; Central: uma unidade ou todas. Traz a data e a hora em que foi gerado (informadas pelo servidor).
 */
export default function ReforcosImpressao({ portal = false }) {
  const [params] = useSearchParams();
  const filtro = Object.fromEntries(params.entries());
  const { dados, carregando, erro } = useDados(portal ? '/api/portal/reforcos/relatorio' : '/api/reforcos/relatorio', filtro);
  useEffect(() => { if (dados) document.title = `Reforços PJES ${fmtData(dados.de)} a ${fmtData(dados.ate)}`; }, [dados]);
  if (!sessaoValida()) return <Navigate to="/" replace />;
  if (carregando && !dados) return <Carregando />;
  if (!dados) return <p className="p-8">{erro}</p>;

  const todas = !portal && !filtro.unidadeId;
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
          <p className="font-bold text-[14px]">SEAP · Central de Custódia · PJES de reforço</p>
          <p className="font-bold text-[16px]">{dados.unidade} · {fmtData(dados.de)} a {fmtData(dados.ate)}</p>
          <p className="text-[#444]">{dados.lancados} reforço(s) lançado(s){dados.cancelados ? ` · ${dados.cancelados} cancelado(s)` : ''}</p>
        </div>
      </header>
      {!dados.reforcos.length ? <p>Nenhum reforço no período.</p> : (
        <table className="w-full border-collapse">
          <thead>
            <tr className="bg-[#e6e6e6] text-left">
              <th className={celula}>Data</th><th className={celula}>Turno</th>{todas && <th className={celula}>Unidade</th>}
              <th className={celula}>Nome</th><th className={celula}>Matrícula</th><th className={celula}>Tipo</th>
              <th className={`${celula} w-[30%]`}>Motivo</th><th className={celula}>Situação</th>
            </tr>
          </thead>
          <tbody>
            {dados.reforcos.map((r) => (
              <tr key={r.id} className={`align-top break-inside-avoid ${r.situacao === 'ESCALADO' ? '' : 'text-[#777]'}`}>
                <td className={`${celula} whitespace-nowrap`}>{fmtData(r.data)}</td>
                <td className={celula}>{rotuloTurno(r.turno)}</td>
                {todas && <td className={celula}>{r.unidade}</td>}
                <td className={celula}>{r.policial}</td>
                <td className={`${celula} whitespace-nowrap`}>{r.matricula}</td>
                <td className={celula}>{rotuloTipoReforco(r.tipoReforco)}</td>
                <td className={`${celula} break-words`}>{r.motivo}</td>
                <td className={celula}>{r.situacao === 'ESCALADO' ? 'Lançado' : 'Cancelado'}</td>
              </tr>
            ))}
          </tbody>
        </table>
      )}
      <footer className="mt-4 text-[#555] text-[10px]">Gerado em {fmtDataHora(dados.geradoEm)}{dados.geradoPor ? ` por ${dados.geradoPor}` : ''}.</footer>
    </div>
  );
}
