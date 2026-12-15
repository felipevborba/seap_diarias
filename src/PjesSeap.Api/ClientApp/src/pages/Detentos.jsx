import React, { useState } from 'react';
import { Link } from 'react-router-dom';
import api from '@seap/api';
import { usePerfil } from '@seap/components/layout/Layout';
import { Alerta, CabecalhoPagina, Campo, Carregando, Icone, Modal, Paginacao, Selo, Vazio, useAviso } from '@seap/components/ui';
import { useDados, useUnidades } from '@seap/lib/useDados';

const ORIGENS = { MANUAL: 'Cadastro manual', CIAB: 'CIAB', LEGADO: 'Sistema antigo' };

// Detentos que já passaram por custódia hospitalar. O cadastro nasce na tela de custódias, pelo prontuário.
export default function Detentos() {
  const perfil = usePerfil();
  const opera = perfil === 'ADMIN' || perfil === 'OPERADOR';
  const avisar = useAviso();
  const unidades = useUnidades();
  const [busca, setBusca] = useState('');
  const [pagina, setPagina] = useState(1);
  const { dados, carregando, erro, recarregar } = useDados('/api/detentos', { busca, page: pagina, pageSize: 50 });
  const [form, setForm] = useState(null);
  const [erroForm, setErroForm] = useState('');

  const salvar = async (e) => {
    e.preventDefault();
    const r = await api.put(`/api/detentos/${form.id}`, { prontuario: form.prontuario, nome: form.nome, unidadeId: form.unidadeId ? Number(form.unidadeId) : null });
    if (!r.success) { setErroForm(r.message); return; }
    avisar(r.message);
    setForm(null);
    recarregar();
  };

  return (
    <>
      <CabecalhoPagina titulo="Detentos" subtitulo="Pessoas privadas de liberdade que passaram por custódia hospitalar. O cadastro é feito ao registrar a custódia, pelo prontuário." />
      <Alerta className="mb-4">{erro}</Alerta>
      <div className="cartao overflow-hidden">
        <div className="p-4 border-b border-outline-variant/60">
          <input className="campo sm:!w-80" placeholder="Nome ou prontuário" value={busca} onChange={(e) => { setBusca(e.target.value); setPagina(1); }} aria-label="Buscar detento" />
        </div>
        {carregando && !dados ? <Carregando /> : !dados?.items.length ? <Vazio icone="person_search" texto="Nenhum detento encontrado." /> : (
          <>
            <div className="overflow-x-auto">
              <table className="tabela">
                <thead><tr><th>Prontuário</th><th>Nome</th><th>Unidade</th><th>Origem do cadastro</th><th>Situação</th>{opera && <th />}</tr></thead>
                <tbody>
                  {dados.items.map((d) => (
                    <tr key={d.id}>
                      <td className="tabular">{d.prontuario}</td>
                      <td className="font-semibold">{d.nome}</td>
                      <td>{d.unidade || '—'}</td>
                      <td>{ORIGENS[d.origem] || d.origem}</td>
                      <td>{d.custodiaAtivaId ? <Link to={`/custodias/${d.custodiaAtivaId}`}><Selo cor="azul">Internado</Selo></Link> : <Selo>Sem internação</Selo>}</td>
                      {opera && <td className="text-right"><button type="button" className="btn-icone" aria-label={`Editar ${d.nome}`} onClick={() => { setErroForm(''); setForm({ ...d, unidadeId: d.unidadeId || '' }); }}><Icone nome="edit" /></button></td>}
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
            <Paginacao pagina={dados.page} totalPaginas={dados.totalPages} totalItens={dados.totalItems} onMudar={setPagina} />
          </>
        )}
      </div>

      <Modal aberto={!!form} titulo="Editar detento" onFechar={() => setForm(null)}
        rodape={<><button type="button" className="btn-secundario" onClick={() => setForm(null)}>Cancelar</button>
          <button type="submit" form="form-detento" className="btn-primario"><Icone nome="save" /> Salvar</button></>}>
        {form && (
          <form id="form-detento" onSubmit={salvar} className="grid grid-cols-3 gap-form-element-gap">
            <Alerta className="col-span-3">{erroForm}</Alerta>
            <Campo rotulo="Prontuário *"><input className="campo tabular" required value={form.prontuario} onChange={(e) => setForm({ ...form, prontuario: e.target.value.replace(/\D/g, '') })} /></Campo>
            <Campo rotulo="Nome *" className="col-span-2"><input className="campo uppercase" required maxLength={255} value={form.nome} onChange={(e) => setForm({ ...form, nome: e.target.value })} /></Campo>
            <Campo rotulo="Unidade" className="col-span-3">
              <select className="campo" value={form.unidadeId} onChange={(e) => setForm({ ...form, unidadeId: e.target.value })}>
                <option value="">{form.unidade && !form.unidadeId ? `${form.unidade} (não cadastrada)` : 'Não informada'}</option>
                {unidades.map((u) => <option key={u.id} value={u.id}>{u.nome}</option>)}
              </select>
            </Campo>
          </form>
        )}
      </Modal>
    </>
  );
}
