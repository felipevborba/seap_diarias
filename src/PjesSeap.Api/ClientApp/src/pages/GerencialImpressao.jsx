import React, { useEffect, useMemo } from 'react';
import { Navigate, useSearchParams } from 'react-router-dom';
import { sessaoValida } from '@seap/api';
import { Carregando, Icone } from '@seap/components/ui';
import { fmtData, fmtDataHora, fmtMoeda, fmtNumero } from '@seap/lib/formato';
import { useDados } from '@seap/lib/useDados';
import { rotuloTurno } from '../lib/custodia';
import { TabelaResumo } from './RelatorioGerencial';

const cel = 'border border-[#999] px-1.5 py-1';

/** Relatório gerencial para imprimir ou salvar em PDF (o navegador gera o arquivo). */
export default function GerencialImpressao() {
  const [params] = useSearchParams();
  const filtro = useMemo(() => ({
    de: params.get('de'), ate: params.get('ate'), base: params.get('base'), detalhe: true,
    unidadeIds: params.getAll('unidadeIds'), gerenciaIds: params.getAll('gerenciaIds'), modalidades: params.getAll('modalidades'),
  }), [params]);
  const { dados, carregando, erro } = useDados('/api/relatorios/gerencial', filtro);
  const titulo = params.get('titulo') || `${fmtData(filtro.de)} a ${fmtData(filtro.ate)}`;
  useEffect(() => { if (dados) document.title = `PJES gerencial ${titulo}`; }, [dados, titulo]);
  if (!sessaoValida()) return <Navigate to="/" replace />;
  if (carregando && !dados) return <Carregando />;
  if (!dados) return <p className="p-8">{erro}</p>;

  const Bloco = ({ t, aba }) => (
    <section className="mb-4">
      <h2 className="font-bold text-[13px] uppercase mb-1">{t}</h2>
      <TabelaResumo dados={dados} aba={aba} compacta />
    </section>
  );
  return (
    <div className="bg-white text-black min-h-screen p-6 print:p-0 text-[11px] leading-snug">
      <style>{'@page { size: A4 landscape; margin: 10mm; } @media print { .nao-imprimir { display: none !important; } }'}</style>
      <div className="nao-imprimir flex gap-2 mb-4">
        <button type="button" className="btn-primario" onClick={() => window.print()}><Icone nome="print" /> Imprimir ou salvar em PDF</button>
        <button type="button" className="btn-secundario" onClick={() => window.close()}>Fechar</button>
      </div>
      <header className="flex items-center gap-3 border-b-2 border-black pb-2 mb-3">
        <img src="/brasao-policia-penal-pe.png" alt="" className="w-12" />
        <div>
          <p className="font-bold text-[14px]">SEAP · Central de Custódia · PJES</p>
          <p className="font-bold text-[16px]">Relatório gerencial · {titulo} ({fmtData(dados.de)} a {fmtData(dados.ate)})</p>
          <p className="text-[#444]">{fmtNumero(dados.total)} PJES · {fmtMoeda(dados.valor)} · {fmtNumero(dados.policiais)} policiais</p>
          <p className="text-[#444]">{dados.filtros}</p>
        </div>
      </header>
      <Bloco t="Por modalidade" aba="porModalidade" />
      <Bloco t="Por unidade" aba="porUnidade" />
      {dados.porGerencia.some((g) => g.rotulo !== 'Sem gerência') && <Bloco t="Por gerência" aba="porGerencia" />}
      {dados.porMes.length > 1 && <Bloco t="Por mês" aba="porMes" />}
      {dados.linhas ? (
        <section className="mb-4" style={{ breakBefore: 'page' }}>
          <h2 className="font-bold text-[13px] uppercase mb-1">Detalhe ({fmtNumero(dados.totalLinhas)})</h2>
          <table className="w-full border-collapse">
            <thead><tr className="bg-[#e6e6e6] text-left"><th className={cel}>Data</th><th className={cel}>Turno</th><th className={cel}>Modalidade</th><th className={cel}>Unidade</th><th className={cel}>Nome</th><th className={cel}>Matrícula</th><th className={cel}>Local / detento / motivo</th></tr></thead>
            <tbody>
              {dados.linhas.map((l, i) => (
                <tr key={i} className="align-top break-inside-avoid">
                  <td className={`${cel} whitespace-nowrap`}>{fmtData(l.data)}</td><td className={cel}>{rotuloTurno(l.turno)}</td><td className={cel}>{l.modalidade}</td>
                  <td className={cel}>{l.unidade}</td><td className={cel}>{l.policial}</td><td className={`${cel} whitespace-nowrap`}>{l.matricula}</td>
                  <td className={cel}>{[l.local, l.detento, l.motivo].filter(Boolean).join(' · ')}</td>
                </tr>
              ))}
            </tbody>
          </table>
        </section>
      ) : <p className="text-[#555]">Detalhe com {fmtNumero(dados.totalLinhas)} linhas: grande demais para imprimir. Use o Excel.</p>}
      <footer className="mt-4 text-[#555] text-[10px]">Gerado em {fmtDataHora(dados.geradoEm)}{dados.geradoPor ? ` por ${dados.geradoPor}` : ''}.</footer>
    </div>
  );
}
