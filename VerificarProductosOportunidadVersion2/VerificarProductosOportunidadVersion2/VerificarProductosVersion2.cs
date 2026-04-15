using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Query;



namespace VerificarProductosOportunidadVersion2
{
    public class VerificarProductosVersion2 : IPlugin
    {
        public string necesitaAprobacion;
        public string aprobado;
        public string stepname;
        public void Execute(IServiceProvider serviceProvider)
        {
            ITracingService tracing = (ITracingService)serviceProvider.GetService(typeof(ITracingService));
            IPluginExecutionContext context = (IPluginExecutionContext)serviceProvider.GetService(typeof(IPluginExecutionContext));
            IOrganizationServiceFactory factory = (IOrganizationServiceFactory)serviceProvider.GetService(typeof(IOrganizationServiceFactory));
            IOrganizationService service = factory.CreateOrganizationService(context.UserId);

            this.necesitaAprobacion = "Sí"; 
            this.aprobado = "No"; 

            if (context.MessageName == "Update")
            {
                try
                {
                    Entity entity = (Entity)context.InputParameters["Target"];

                    // Nos interesa solo la entidad del BPF
                    if (entity.LogicalName != "leadtoopportunitysalesprocess")
                        return;

                    // Validamos si se está actualizando la etapa activa
                    if (!entity.Contains("activestageid"))
                        return;

                    // Nuevo stage
                    EntityReference nuevoStage = (EntityReference)entity["activestageid"];

                    // Stage anterior (PreImage)
                    Entity preImage = null;
                    if (context.PreEntityImages.Contains("PreImage"))
                        preImage = context.PreEntityImages["PreImage"];

                    if (preImage == null || !preImage.Contains("activestageid"))
                        return;

                    EntityReference stageAnterior = (EntityReference)preImage["activestageid"];

                    // IDs de las etapas (Relevamiento y Propuesta)
                    Guid etapaRelevamiento = new Guid("bfc9108c-8389-406b-9166-2c3298a2e41f");
                    Guid etapaPropuesta = new Guid("3a275c22-fc45-4e89-97fc-41e5ec578743");

                    // Si están pasando de Relevamiento a Propuesta
                    //if (stageAnterior.Id == etapaRelevamiento && nuevoStage.Id == etapaPropuesta)
                    if (stageAnterior.Id == etapaRelevamiento && nuevoStage.Id != etapaRelevamiento)
                    {
                        
                        //id  oportunudad
                        // Obtener la oportunidad relacionada al proceso
                        Guid opportunityId = ((EntityReference)preImage["opportunityid"]).Id;

                        VerificarTipoDeCambio(service, opportunityId);

                        QueryExpression query = new QueryExpression("opportunityproduct")
                        {
                            ColumnSet = new ColumnSet("cedi_necesitaaprobacion", "cedi_aprobado", "productname", "cedi_precioventatotal",
                            "cedi_rentabilidadporcentaje"),
                            Criteria = new FilterExpression
                            {
                                Conditions =
                            {
                                new ConditionExpression("opportunityid", ConditionOperator.Equal, opportunityId),

                            }
                            }
                        };

                        var productos = service.RetrieveMultiple(query);

                        tracing.Trace($"Número de productos encontrados: {productos.Entities.Count}");

                        if (productos.Entities.Count == 0)
                            throw new InvalidPluginExecutionException("Para avanzar, debe cargar al menos un producto o servicio");

                        int num = 0;
                        foreach (Entity producto in productos.Entities)
                        {
                            if (producto.FormattedValues["cedi_necesitaaprobacion"] == this.necesitaAprobacion &&
                                producto.FormattedValues["cedi_aprobado"] == this.aprobado)
                            {
                                ++num;
                            }
                        }

                        if (num == 1)
                            throw new InvalidPluginExecutionException($"Hay ({num}) producto o servicio que requiere aprobación");
                        if (num > 1)
                            throw new InvalidPluginExecutionException($"Hay ({num}) productos o servicios que requieren aprobación");
                      
                    }
                }

                catch (Exception ex)
                {
                    tracing.Trace("Error en GetAccessToken plugin: " + ex.ToString());
                    throw new InvalidPluginExecutionException(  ex.Message, ex);
                }
            }

        }

        private void VerificarTipoDeCambio(IOrganizationService service, Guid oportunidadId)
        {
            // 1️⃣ Recuperar campos necesarios de la oportunidad
            ColumnSet columnSet = new ColumnSet(
                "cedi_aprobadotipodecambio",
                "cedi_tipodecambio"
            );

            Entity oportunidad = service.Retrieve("opportunity", oportunidadId, columnSet);

            // 2️⃣ Buscar productos relacionados que estén en pesos
            QueryExpression query = new QueryExpression("opportunityproduct")
            {
                ColumnSet = new ColumnSet("cedi_esenpesos"),
                Distinct = false
            };

            // Filtro principal
            FilterExpression filter = new FilterExpression(LogicalOperator.And);
            filter.AddCondition("opportunityid", ConditionOperator.Equal, oportunidad.Id);
            filter.AddCondition("cedi_esenpesos", ConditionOperator.Equal, true);

            query.Criteria.AddFilter(filter);

            EntityCollection productos = service.RetrieveMultiple(query);

            // 3️⃣ Validaciones
            if (oportunidad.Contains("cedi_aprobadotipodecambio") &&
                oportunidad.GetAttributeValue<bool>("cedi_aprobadotipodecambio") == false)
            {
                throw new InvalidPluginExecutionException("Para avanzar, espere la aprobación del tipo de cambio");
            }

            if (!oportunidad.Contains("cedi_tipodecambio") && productos.Entities.Count > 0)
            {
                throw new InvalidPluginExecutionException("Tiene productos en pesos con un tipo de cambio vacío. Modifique el tipo de cambio o elimine los productos");
            }
        }



    }
}
