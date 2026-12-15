import React, { useEffect } from 'react';
import { Navigate, useSearchParams } from 'react-router-dom';
import { sessaoValida } from '@seap/api';
import { Carregando, Icone } from '@seap/components/ui';
import { fmtData, fmtDataHora } from '@seap/lib/formato';
import { useDados } from '@seap/lib/useDados';

const SEMANA = ['domingo', 'segunda-feira', 'terça-feira', 'quarta-feira', 'quinta-feira', 'sexta-feira', 'sábado'];

function Turno({ linhas }) {
  const ativos = linhas.filter((l) => l.situacao === 'ESCALADO');
  if (!ativos.length) return <span className="text-[#777]">—</span>;
  return (
    <ul>
      {ativos.map((l) => (
        <li key={l.id} className={l.emergencial ? 'text-[#b00020] font-semibold' : ''}>
          {l.servidorId ? `${l.policial}${l.matricula ? ` · ${l.matricula}` : ''}${l.lotacaoPolicial ? ` · ${l.lotacaoPolicial}` : ''}` : 'VAGA EMERGENCIAL'}
          {l.emergencial && l.servidorId ? ' (emergencial)' : ''}
        </li>
      ))}
    </ul>
  );
}

/**
 * Escala diária para imprimir ou salvar em PDF (o navegador gera o arquivo). Como nada é apagado, a escala de
 * qualquer data passada continua igual, mesmo depois da alta do preso.
 */
export default function EscalaImpressao({ portal = false }) {
  const [params] = useSearchParams();
  const data = params.get('data');
  const { dados, carregando, erro } = useDados(portal ? '/api/portal/escala-publicada' : '/api/escala/dia', { data });
  useEffect(() => { if (dados) document.title = `Escala PJES ${fmtData(data)}`; }, [dados, data]);
  if (!sessaoValida()) return <Navigate to="/" replace />;
  if (carregando && !dados) return <Carregando />;
  if (!dados) return <p className="p-8">{erro}</p>;

  const dia = new Date(`${data}T12:00:00`);
  const blocos = [['Apresentações', dados.apresentacoes], ['Custódias hospitalares', dados.custodias]].filter(([, l]) => l.length);
  return (
    <div className="bg-white text-black min-h-screen p-6 print:p-0 text-[12px] leading-snug">
      <style>{'@page { size: A4; margin: 12mm; } @media print { .nao-imprimir { display: none !important; } }'}</style>
      <div className="nao-imprimir flex gap-2 mb-4">
        <button type="button" className="btn-primario" onClick={() => window.print()}><Icone nome="print" /> Imprimir ou salvar em PDF</button>
        <button type="button" className="btn-secundario" onClick={() => window.close()}>Fechar</button>
      </div>
      <header className="flex items-center gap-3 border-b-2 border-black pb-2 mb-3">
        <img src="/brasao-policia-penal-pe.png" alt="" className="w-12" />
        <div>
          <p className="font-bold text-[14px]">SEAP · Central de Custódia · PJES</p>
          <p className="font-bold text-[16px]">Escala de {fmtData(data)} ({SEMANA[dia.getDay()]})</p>
          <p className="text-[#444]">
            {dados.publicacoes.map((p) => `${p.tipo === 'CUSTODIA' ? 'Custódias' : 'Apresentações'}: ${p.publicada ? `publicada em ${fmtDataHora(p.publicadaEm)}` : 'não publicada'}`).join(' · ')}
          </p>
        </div>
      </header>
      {!blocos.length && <p>Nenhum evento escalado nesta data.</p>}
      {blocos.map(([titulo, lista]) => (
        <section key={titulo} className="mb-4">
          <h2 className="font-bold text-[13px] uppercase mb-1">{titulo}</h2>
          <table className="w-full border-collapse">
            <thead>
              <tr className="bg-[#e6e6e6]">
                <th className="border border-[#999] px-1.5 py-1 text-left w-[28%]">Local / custodiado</th>
                <th className="border border-[#999] px-1.5 py-1 text-left">Dia</th>
                <th className="border border-[#999] px-1.5 py-1 text-left">Noite</th>
              </tr>
            </thead>
            <tbody>
              {lista.map((ev) => (
                <tr key={`${ev.tipo}${ev.custodiaId || ev.localId}`} className="align-top break-inside-avoid">
                  <td className="border border-[#999] px-1.5 py-1">
                    <p className="font-bold">{ev.localSigla ? `${ev.localSigla} · ${ev.local}` : ev.local}</p>
                    {ev.detento && <p>{ev.detento} · pront. {ev.prontuario}{ev.unidadeDetento ? ` (${ev.unidadeDetento})` : ''}</p>}
                    {ev.setor && <p className="text-[#444]">{ev.setor}</p>}
                  </td>
                  <td className="border border-[#999] px-1.5 py-1"><Turno linhas={ev.dia} /></td>
                  <td className="border border-[#999] px-1.5 py-1"><Turno linhas={ev.noite} /></td>
                </tr>
              ))}
            </tbody>
          </table>
        </section>
      ))}
      <footer className="mt-4 text-[#555] text-[10px]">Em vermelho, vagas emergenciais. Gerado em {fmtDataHora(new Date().toISOString())}.</footer>
    </div>
  );
}
