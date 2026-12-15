import React, { useState } from 'react';
import api from '@seap/api';
import { usePerfil } from '@seap/components/layout/Layout';
import { Alerta, CabecalhoPagina, Campo, Carregando, Icone, Modal, Selo, Vazio, useAviso } from '@seap/components/ui';
import CampoData from '@seap/components/ui/CampoData';
import { fmtData, fmtDataHora, fmtMoeda } from '@seap/lib/formato';
import { useDados } from '@seap/lib/useDados';
import { COMPORTAMENTOS, recarregarModalidades } from '../lib/modalidades';

const inicioMes = () => { const d = new Date(); return `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, '0')}-01`; };
const hoje = () => { const d = new Date(); return `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, '0')}-${String(d.getDate()).padStart(2, '0')}`; };

/**
 * Modalidades do PJES e valores por vigência (pedido da Central, 02/12/2026). Mudanças da legislação entram aqui,
 * sem nova versão do sistema: renomear, desativar ou criar modalidade e cadastrar o valor a partir de uma data.
 */
export default function Modalidades() {
  const admin = usePerfil() === 'ADMIN';
  const avisar = useAviso();
  const mods = useDados('/api/modalidades');
  const valores = useDados('/api/modalidades/valores');
  const [form, setForm] = useState(null);
  const [valor, setValor] = useState(null);
  const [erroForm, setErroForm] = useState('');

  const salvar = async (e) => {
    e.preventDefault();
    const corpo = { nome: form.nome, nomePlural: form.nomePlural, ativa: form.ativa, ordem: Number(form.ordem) || 0 };
    const r = form.codigo ? await api.put(`/api/modalidades/${form.codigo}`, corpo) : await api.post('/api/modalidades', corpo);
    if (!r.success) { setErroForm(r.message); return; }
    avisar(r.message);
    setForm(null);
    mods.recarregar();
    recarregarModalidades();
  };

  const salvarValor = async (e) => {
    e.preventDefault();
    const texto = String(valor.valor).trim();
    const numero = Number(texto.includes(',') ? texto.replace(/\./g, '').replace(',', '.') : texto);
    const r = await api.post('/api/modalidades/valores', { modalidade: valor.modalidade || null, valor: numero, vigenteDesde: valor.vigenteDesde, fundamento: valor.fundamento });
    if (!r.success) { setErroForm(r.message); return; }
    avisar(r.message);
    setValor(null);
    valores.recarregar();
    mods.recarregar();
    recarregarModalidades();
  };

  const excluirValor = async (v) => {
    if (!window.confirm(`Excluir o valor de ${fmtMoeda(v.valor)} que começaria em ${fmtData(v.vigenteDesde)}?`)) return;
    const r = await api.del(`/api/modalidades/valores/${v.id}`);
    avisar(r.message, r.success ? 'sucesso' : 'erro');
    if (r.success) { valores.recarregar(); mods.recarregar(); recarregarModalidades(); }
  };

  const vigente = (v) => v.vigenteDesde <= hoje() && (!v.vigenteAte || v.vigenteAte >= hoje());

  return (
    <>
      <CabecalhoPagina titulo="Modalidades e valores" subtitulo="Modalidades do PJES e o valor pago por PJES, com a data a partir da qual cada valor vale."
        acoes={admin && <button type="button" className="btn-primario" onClick={() => { setErroForm(''); setForm({ nome: '', nomePlural: '', ativa: true, ordem: '' }); }}><Icone nome="add" /> Nova modalidade</button>} />

      <section className="mb-gutter-grid">
        <Alerta className="mb-3">{mods.erro}</Alerta>
        <div className="cartao overflow-hidden">
          {mods.carregando && !mods.dados ? <Carregando /> : (
            <div className="overflow-x-auto">
              <table className="tabela">
                <thead><tr><th>Modalidade</th><th>Como é lançada</th><th className="text-right">Valor hoje</th><th>Situação</th>{admin && <th />}</tr></thead>
                <tbody>
                  {mods.dados?.map((m) => (
                    <tr key={m.codigo} className={m.ativa ? '' : 'opacity-60'}>
                      <td><span className="font-semibold">{m.nome}</span><div className="font-label-md text-label-md text-on-surface-variant">Plural: {m.nomePlural} · código {m.codigo}</div></td>
                      <td className="max-w-sm">{COMPORTAMENTOS[m.comportamento]}</td>
                      <td className="text-right tabular whitespace-nowrap">{m.valorVigente != null ? fmtMoeda(m.valorVigente) : '—'}</td>
                      <td>{m.ativa ? <Selo cor="verde">Ativa</Selo> : <Selo>Desativada</Selo>}</td>
                      {admin && <td className="text-right"><button type="button" className="btn-icone" aria-label={`Editar ${m.nome}`} onClick={() => { setErroForm(''); setForm({ ...m }); }}><Icone nome="edit" /></button></td>}
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          )}
        </div>
        <p className="font-label-md text-label-md text-on-surface-variant mt-2">
          Desativar impede novos lançamentos da modalidade; o que já foi lançado continua nos relatórios. Uma modalidade nova é lançada pela Central na tela de Fiscalização e outros.
        </p>
      </section>

      <section>
        <div className="flex flex-wrap items-end justify-between gap-3 mb-3">
          <div>
            <h3 className="font-headline-sm text-headline-sm text-primary">Valores por vigência</h3>
            <p className="font-body-md text-body-md text-on-surface-variant">Cada PJES é pago pelo valor vigente na data dele. O valor de uma modalidade, quando existe, prevalece sobre o valor geral.</p>
          </div>
          {admin && <button type="button" className="btn-secundario" onClick={() => { setErroForm(''); setValor({ modalidade: '', valor: '', vigenteDesde: inicioMes(), fundamento: '' }); }}><Icone nome="add" /> Novo valor</button>}
        </div>
        <Alerta className="mb-3">{valores.erro}</Alerta>
        <div className="cartao overflow-hidden">
          {valores.carregando && !valores.dados ? <Carregando /> : !valores.dados?.length ? <Vazio icone="payments" texto="Nenhum valor cadastrado." /> : (
            <div className="overflow-x-auto">
              <table className="tabela">
                <thead><tr><th>Vale para</th><th className="text-right">Valor</th><th>Vigência</th><th>Fundamento</th><th>Cadastro</th>{admin && <th />}</tr></thead>
                <tbody>
                  {valores.dados.map((v) => (
                    <tr key={v.id}>
                      <td>{v.modalidadeNome || <span className="font-semibold">Todas (valor geral)</span>}</td>
                      <td className="text-right tabular whitespace-nowrap font-semibold">{fmtMoeda(v.valor)}</td>
                      <td className="whitespace-nowrap">
                        {fmtData(v.vigenteDesde)} {v.vigenteAte ? `a ${fmtData(v.vigenteAte)}` : 'em diante'}
                        <div>{vigente(v) ? <Selo cor="verde">Em vigor</Selo> : v.excluivel ? <Selo cor="amarelo">Futuro</Selo> : <Selo>Encerrado</Selo>}</div>
                      </td>
                      <td className="max-w-sm break-words">{v.fundamento}</td>
                      <td className="font-label-md text-label-md text-on-surface-variant whitespace-nowrap">{v.criadoPor}<div>{fmtDataHora(v.criadoEm)}</div></td>
                      {admin && <td className="text-right">{v.excluivel && <button type="button" className="btn-icone hover:!text-error" aria-label="Excluir valor futuro" onClick={() => excluirValor(v)}><Icone nome="delete" /></button>}</td>}
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          )}
        </div>
      </section>

      <Modal aberto={!!form} titulo={form?.codigo ? 'Editar modalidade' : 'Nova modalidade'} onFechar={() => setForm(null)} largura="max-w-xl"
        rodape={<><button type="button" className="btn-secundario" onClick={() => setForm(null)}>Cancelar</button><button type="submit" form="form-modalidade" className="btn-primario"><Icone nome="save" /> Salvar</button></>}>
        {form && (
          <form id="form-modalidade" onSubmit={salvar} className="grid grid-cols-1 sm:grid-cols-2 gap-form-element-gap">
            <Alerta className="sm:col-span-2">{erroForm}</Alerta>
            <Campo rotulo="Nome *"><input className="campo" required maxLength={80} autoFocus value={form.nome} onChange={(e) => setForm({ ...form, nome: e.target.value })} placeholder="Ex.: Escolta de visita" /></Campo>
            <Campo rotulo="Nome no plural *"><input className="campo" required maxLength={80} value={form.nomePlural} onChange={(e) => setForm({ ...form, nomePlural: e.target.value })} placeholder="Ex.: Escoltas de visita" /></Campo>
            <Campo rotulo="Ordem nos relatórios"><input className="campo" type="number" min={0} value={form.ordem} onChange={(e) => setForm({ ...form, ordem: e.target.value })} /></Campo>
            <label className="flex items-center gap-2 self-end pb-2"><input type="checkbox" checked={form.ativa} onChange={(e) => setForm({ ...form, ativa: e.target.checked })} /> Ativa (aceita novos lançamentos)</label>
            <div className="sm:col-span-2">
              <Selo>{form.codigo ? COMPORTAMENTOS[form.comportamento] : `Modalidade nova: ${COMPORTAMENTOS.AVULSO.toLowerCase()}. Usa o valor geral, salvo se você cadastrar um valor próprio.`}</Selo>
            </div>
          </form>
        )}
      </Modal>

      <Modal aberto={!!valor} titulo="Novo valor" onFechar={() => setValor(null)} largura="max-w-xl"
        rodape={<><button type="button" className="btn-secundario" onClick={() => setValor(null)}>Cancelar</button><button type="submit" form="form-valor" className="btn-primario"><Icone nome="save" /> Salvar</button></>}>
        {valor && (
          <form id="form-valor" onSubmit={salvarValor} className="grid grid-cols-1 sm:grid-cols-2 gap-form-element-gap">
            <Alerta className="sm:col-span-2">{erroForm}</Alerta>
            <Campo rotulo="Vale para *" className="sm:col-span-2">
              <select className="campo" value={valor.modalidade} onChange={(e) => setValor({ ...valor, modalidade: e.target.value })}>
                <option value="">Todas as modalidades (valor geral)</option>
                {mods.dados?.map((m) => <option key={m.codigo} value={m.codigo}>Só {m.nome}</option>)}
              </select>
            </Campo>
            <Campo rotulo="Valor por PJES (R$) *"><input className="campo tabular" required inputMode="decimal" value={valor.valor} onChange={(e) => setValor({ ...valor, valor: e.target.value })} placeholder="200,00" /></Campo>
            <Campo rotulo="Vale a partir de *"><CampoData required min={inicioMes()} value={valor.vigenteDesde} onChange={(e) => setValor({ ...valor, vigenteDesde: e.target.value })} /></Campo>
            <Campo rotulo="Fundamento" className="sm:col-span-2"><input className="campo" maxLength={500} value={valor.fundamento} onChange={(e) => setValor({ ...valor, fundamento: e.target.value })} placeholder="Ex.: Decreto nº ..., de dd/mm/aaaa" /></Campo>
            <div className="sm:col-span-2"><Selo>O valor não pode começar antes do mês atual: os meses anteriores já foram fechados. Um valor cadastrado não é editado; para mudar, cadastre outra vigência.</Selo></div>
          </form>
        )}
      </Modal>
    </>
  );
}
