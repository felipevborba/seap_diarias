import React, { useEffect } from 'react';
import { Navigate, useSearchParams } from 'react-router-dom';
import { sessaoValida } from '@seap/api';
import { Carregando, Icone } from '@seap/components/ui';
import { fmtData, fmtDataHora } from '@seap/lib/formato';
import { useDados } from '@seap/lib/useDados';

const cel = 'border border-[#999] px-1.5 py-1';

function Bloco({ titulo, itens, inicio }) {
  return (
    <section className="mb-4 break-inside-avoid">
      <table className="w-full border-collapse">
        <thead>
          <tr className="bg-[#e6e6e6] text-left">
            <th className={`${cel} w-8`}>Nº</th><th className={cel}>Unidade</th><th className={cel}>Prontuário</th><th className={cel}>{titulo}</th>
            <th className={cel}>Hospital</th><th className={cel}>Cidade</th><th className={`${cel} text-right`}>Cotas</th><th className={cel}>Data</th><th className={cel}>Gerenciado pela</th>
          </tr>
        </thead>
        <tbody>
          {!itens.length && <tr><td className={cel} colSpan={9}>Nenhuma.</td></tr>}
          {itens.map((c, i) => (
            <tr key={c.custodiaId}>
              <td className={cel}>{inicio + i}</td><td className={cel}>{c.unidade}</td><td className={`${cel} tabular`}>{c.prontuario}</td><td className={cel}>{c.detento}</td>
              <td className={cel}>{c.hospital}</td><td className={cel}>{c.cidade}</td><td className={`${cel} text-right`}>{c.cotas}</td>
              <td className={`${cel} whitespace-nowrap`}>{fmtData(c.dataEntrada)}</td><td className={cel}>{c.gerenciadoPor}</td>
            </tr>
          ))}
        </tbody>
      </table>
    </section>
  );
}

/** Mapa de custódias do dia, no formato do mapa da Central (26/11/2026), para imprimir ou salvar em PDF. */
export default function MapaCustodiasImpressao() {
  const [params] = useSearchParams();
  const data = params.get('data') || undefined;
  const { dados, carregando, erro } = useDados('/api/custodias/mapa', { data });
  useEffect(() => { if (dados) document.title = `Mapa de custódias ${fmtData(dados.data)}`; }, [dados]);
  if (!sessaoValida()) return <Navigate to="/" replace />;
  if (carregando && !dados) return <Carregando />;
  if (!dados) return <p className="p-8">{erro}</p>;
  const extenso = new Date(`${dados.data}T12:00:00`).toLocaleDateString('pt-BR', { day: '2-digit', month: 'long', year: 'numeric' }).toUpperCase();
  return (
    <div className="bg-white text-black min-h-screen p-6 print:p-0 text-[11px] leading-snug">
      <style>{'@page { size: A4 landscape; margin: 10mm; } @media print { .nao-imprimir { display: none !important; } }'}</style>
      <div className="nao-imprimir flex gap-2 mb-4">
        <button type="button" className="btn-primario" onClick={() => window.print()}><Icone nome="print" /> Imprimir ou salvar em PDF</button>
        <button type="button" className="btn-secundario" onClick={() => window.close()}>Fechar</button>
      </div>
      <header className="text-center border-b-2 border-black pb-2 mb-3">
        <img src="/brasao-policia-penal-pe.png" alt="" className="w-12 mx-auto" />
        <p className="font-bold">SECRETARIA DE ADMINISTRAÇÃO PENITENCIÁRIA E RESSOCIALIZAÇÃO</p>
        <p className="font-bold">CENTRAL DE CUSTÓDIA E PJES - CCPJES</p>
        <p>{extenso}</p>
        <p className="font-bold text-[14px] mt-1">RELAÇÃO DAS CUSTÓDIAS PELA CENTRAL DE PJES</p>
      </header>
      <Bloco titulo="Detentos" itens={dados.capital} inicio={1} />
      <Bloco titulo="Detentos do interior custodiados pela Central" itens={dados.interior} inicio={dados.capital.length + 1} />
      <Bloco titulo="Detentos custodiados pela unidade" itens={dados.pelaUnidade} inicio={1} />
      <footer className="mt-2 text-[#555] text-[10px]">
        {dados.capital.length + dados.interior.length} custódias da Central · {dados.pelaUnidade.length} pela unidade · Gerado em {fmtDataHora(dados.geradoEm)}.
      </footer>
    </div>
  );
}
