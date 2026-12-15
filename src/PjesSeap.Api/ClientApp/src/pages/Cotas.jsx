import React, { useState } from 'react';
import api from '@seap/api';
import { usePerfil } from '@seap/components/layout/Layout';
import { Alerta, CabecalhoPagina, Campo, Carregando, Icone, Modal, Vazio, useAviso } from '@seap/components/ui';
import { Indicador } from '@seap/components/ui/Graficos';
import { fmtNumero } from '@seap/lib/formato';
import { useDados, useUnidades } from '@seap/lib/useDados';
import { inicioMesIso } from '../lib/custodia';

export const mesDe = (iso) => iso.slice(0, 7);
export const mesIso = (m) => `${m}-01`;
export const somarMes = (m, n) => { const [a, b] = m.split('-').map(Number); const d = new Date(a, b - 1 + n, 1); return `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, '0')}`; };
const rotuloMes = (m) => m.split('-').reverse().join('/');

/** Seletor de mês com setas (cotas, reforços). */
export function SeletorMes({ mes, onChange }) {
  return (
    <div className="flex items-end gap-2">
      <label className="flex flex-col gap-1.5"><span className="rotulo">Mês</span>
        <input type="month" className="campo !w-48" value={mes} onChange={(e) => e.target.value && onChange(e.target.value)} /></label>
      <button type="button" className="btn-icone" aria-label="Mês anterior" onClick={() => onChange(somarMes(mes, -1))}><Icone nome="chevron_left" /></button>
      <button type="button" className="btn-icone" aria-label="Próximo mês" onClick={() => onChange(somarMes(mes, 1))}><Icone nome="chevron_right" /></button>
    </div>
  );
}

// Cotas de reforço por unidade e teto de PJES da SEAP no mês. Só conta o que está escalado e gera pagamento.
export default function Cotas() {
  const admin = usePerfil() === 'ADMIN';
  const avisar = useAviso();
  const unidades = useUnidades();
  const [mes, setMes] = useState(mesDe(inicioMesIso()));
  const { dados: d, carregando, erro, recarregar } = useDados('/api/cotas', { mes: mesIso(mes) });
  const [form, setForm] = useState(null);
  const [erroForm, setErroForm] = useState('');

  const salvar = async (e) => {
    e.preventDefault();
    const r = form.teto
      ? await api.put('/api/cotas/teto', { mes: mesIso(mes), quantidade: Number(form.valor) })
      : await api.put('/api/cotas', { mes: mesIso(mes), unidadeId: Number(form.unidadeId), reforco: Number(form.valor) });
    if (!r.success) { setErroForm(r.message); return; }
    avisar(r.message);
    setForm(null);
    recarregar();
  };
  const copiar = async () => {
    if (!window.confirm(`Copiar as cotas de ${rotuloMes(somarMes(mes, -1))} para ${rotuloMes(mes)}? Unidades que já têm cota neste mês não mudam.`)) return;
    const r = await api.post('/api/cotas/copiar', { de: mesIso(somarMes(mes, -1)), para: mesIso(mes) });
    avisar(r.message, r.success ? 'sucesso' : 'erro');
    recarregar();
  };

  return (
    <>
      <CabecalhoPagina titulo="Cotas e teto" subtitulo="Cotas mensais de reforço por unidade e o teto de PJES da SEAP. O serviço ordinário da Central não entra na conta (não gera pagamento)."
        acoes={admin && <><button type="button" className="btn-secundario" onClick={copiar}><Icone nome="content_copy" /> Copiar do mês anterior</button>
          <button type="button" className="btn-primario" onClick={() => { setErroForm(''); setForm({ unidadeId: '', valor: '' }); }}><Icone nome="add" /> Cota de unidade</button></>} />
      <div className="cartao p-4 mb-4"><SeletorMes mes={mes} onChange={setMes} /></div>
      <Alerta className="mb-4">{erro}</Alerta>
      {carregando && !d ? <Carregando /> : d && (
        <>
          <div className="grid grid-cols-2 xl:grid-cols-6 gap-gutter-grid mb-gutter-grid">
            <div className="col-span-2">
              <Indicador destaque rotulo="Saldo do teto no mês" valor={fmtNumero(d.saldo)} detalhe={`${fmtNumero(d.total)} de ${fmtNumero(d.teto)} PJES${d.tetoPadrao ? ' (teto padrão)' : ''}`} />
              {admin && <button type="button" className="mt-2 font-label-md text-label-md text-primary font-semibold hover:underline" onClick={() => { setErroForm(''); setForm({ teto: true, valor: String(d.teto) }); }}>Alterar o teto deste mês</button>}
            </div>
            <Indicador rotulo="Custódias" valor={fmtNumero(d.custodia)} />
            <Indicador rotulo="Apresentações" valor={fmtNumero(d.apresentacao)} />
            <Indicador rotulo="Reforços" valor={fmtNumero(d.reforco)} />
            <Indicador rotulo="Serviço ordinário" valor={fmtNumero(d.servicoOrdinario)} detalhe="Fora do teto e do pagamento" />
          </div>
          <div className="cartao overflow-hidden">
            {!d.unidades.length ? <Vazio icone="request_quote" texto="Nenhuma cota de reforço neste mês." /> : (
              <div className="overflow-x-auto">
                <table className="tabela">
                  <thead><tr><th>Unidade</th><th className="text-right">Cota de reforço</th><th className="text-right">Usadas</th><th className="text-right">Saldo</th>{admin && <th />}</tr></thead>
                  <tbody>
                    {d.unidades.map((u) => (
                      <tr key={u.unidadeId}>
                        <td className="font-semibold">{u.unidade}</td>
                        <td className="text-right tabular">{fmtNumero(u.cota)}</td>
                        <td className="text-right tabular">{fmtNumero(u.usadas)}</td>
                        <td className={`text-right tabular font-semibold ${u.saldo <= 0 ? 'text-error' : ''}`}>{fmtNumero(u.saldo)}</td>
                        {admin && <td className="text-right">{u.unidadeId > 0 && <button type="button" className="btn-icone" aria-label={`Alterar cota de ${u.unidade}`} onClick={() => { setErroForm(''); setForm({ unidadeId: String(u.unidadeId), valor: String(u.cota), nome: u.unidade }); }}><Icone nome="edit" /></button>}</td>}
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>
            )}
          </div>
        </>
      )}
      <Modal aberto={!!form} titulo={form?.teto ? 'Teto de PJES do mês' : 'Cota de reforço'} onFechar={() => setForm(null)}
        rodape={<><button type="button" className="btn-secundario" onClick={() => setForm(null)}>Cancelar</button><button type="submit" form="form-cota" className="btn-primario"><Icone nome="save" /> Salvar</button></>}>
        {form && (
          <form id="form-cota" onSubmit={salvar} className="flex flex-col gap-form-element-gap">
            <Alerta>{erroForm}</Alerta>
            {!form.teto && (
              <Campo rotulo="Unidade *">
                <select className="campo" required value={form.unidadeId} disabled={!!form.nome} onChange={(e) => setForm({ ...form, unidadeId: e.target.value })}>
                  <option value="">Escolha</option>{unidades.map((u) => <option key={u.id} value={u.id}>{u.nome}</option>)}
                </select>
              </Campo>
            )}
            <Campo rotulo={form.teto ? 'PJES no mês (todas as unidades e tipos) *' : 'Reforços no mês *'}>
              <input className="campo tabular" type="number" min={0} required value={form.valor} onChange={(e) => setForm({ ...form, valor: e.target.value })} />
            </Campo>
          </form>
        )}
      </Modal>
    </>
  );
}
