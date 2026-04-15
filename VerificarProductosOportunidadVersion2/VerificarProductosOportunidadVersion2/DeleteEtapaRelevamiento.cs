using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;


using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Query;

namespace VerificarProductosOportunidadVersion2
{
    public class DeleteEtapaRelevamiento : IPlugin
    {
        public void Execute(IServiceProvider serviceProvider)
        {
            ITracingService tracing = (ITracingService)serviceProvider.GetService(typeof(ITracingService));
            IPluginExecutionContext context = (IPluginExecutionContext)serviceProvider.GetService(typeof(IPluginExecutionContext));
            IOrganizationServiceFactory factory = (IOrganizationServiceFactory)serviceProvider.GetService(typeof(IOrganizationServiceFactory));
            IOrganizationService service = factory.CreateOrganizationService(context.UserId);

            try
            {
                // Solo aplicar en eliminación de productos de oportunidad
                if (context.MessageName != "Delete" || context.PrimaryEntityName != "opportunityproduct")
                    return;

                EntityReference targetRef = (EntityReference)context.InputParameters["Target"];
                Guid opportunityProductId = targetRef.Id;

                // Recuperar la oportunidad asociada al producto
                ColumnSet columnasProducto = new ColumnSet("opportunityid");
                Entity producto = service.Retrieve("opportunityproduct", opportunityProductId, columnasProducto);

                if (!producto.Contains("opportunityid"))
                    return;

                Guid oportunidadId = producto.GetAttributeValue<EntityReference>("opportunityid").Id;

                // Buscar el proceso activo (leadtoopportunitysalesprocess) para esa oportunidad
                QueryExpression query = new QueryExpression("leadtoopportunitysalesprocess")
                {
                    ColumnSet = new ColumnSet("activestageid"),
                    Criteria = new FilterExpression(LogicalOperator.And)
                };

                query.Criteria.AddCondition("opportunityid", ConditionOperator.Equal, oportunidadId);

                EntityCollection procesos = service.RetrieveMultiple(query);

                if (procesos.Entities.Count == 0)
                    return; // no hay proceso activo → no bloquea eliminación

                Entity proceso = procesos.Entities[0];

                if (!proceso.Contains("activestageid"))
                    return;

                EntityReference etapaActual = proceso.GetAttributeValue<EntityReference>("activestageid");

                // GUID de la etapa "Relevamiento"
                Guid etapaRelevamiento = new Guid("bfc9108c-8389-406b-9166-2c3298a2e41f");

                // Si la oportunidad NO está en etapa Relevamiento → lanzar error
                if (etapaActual.Id != etapaRelevamiento)
                {
                    throw new InvalidPluginExecutionException("No se puede eliminar productos en esta etapa. Solo permitido en Relevamiento.");
                }
            }
            catch (Exception ex)
            {
                tracing.Trace("Error en DeleteEtapaRelevamiento: " + ex.ToString());
                throw;
            }
        }
    }
}