using System;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using Database.Models;
using API.Models;
using API.Supports.Bases;
using Core.BizLogics;
using Database.Supports.Contexts;
using Microsoft.Extensions.Configuration;
using Core.Supports.Clients;
using Core.Supports.Exceptions;
using System.Net;
using Microsoft.AspNetCore.Authorization;
using System.Collections.Generic;
using System.Security.Claims;
using Core.Supports.Idempotency;

namespace API.Controllers
{
    [Authorize]
    [ApiController]
    [Route("[controller]")]
    public class RecognitionsController : BaseController<RecognitionModel, RecognitionsBizLogic>
    {
        private readonly IdempotencyStore<RecognizedSongModel> _idempotencyStore;

        public RecognitionsController(ILogger<RecognitionsController> logger, PopAppContext context, IConfiguration configuration, AudDClient audDClient, LastFMClient lastFMClient, ILogger<RecognitionsBizLogic> bizLogicLogger, IdempotencyStore<RecognizedSongModel> idempotencyStore) : base(logger)
        {
            BizLogic = new RecognitionsBizLogic(configuration, context, audDClient, lastFMClient, bizLogicLogger);
            _idempotencyStore = idempotencyStore;
        }

        [NonAction]
        public override Task<IActionResult> Get(int id)
        {
            return base.Get(id);    
        }

        [NonAction]
        public override Task<IActionResult> GetAll([FromQuery] IDictionary<string, string> query = null)
        {
            return base.GetAll(query);
        }

        [NonAction]
        public override Task<IActionResult> Post([FromBody] RecognitionModel request)
        {
            return base.Post(request);
        }

        [NonAction]
        public override Task<IActionResult> Put(int id, [FromBody] RecognitionModel request)
        {
            return base.Put(id, request);
        }

        [NonAction]
        public override Task<IActionResult> Delete(int id)
        {
            return base.Delete(id);
        }

        [HttpPost]
        [ProducesResponseType(typeof(RecognizedSongModel), (int)HttpStatusCode.OK)]
        public async Task<IActionResult> Recognize([FromBody] RecognitionRequestModel request)
        {
            if (!TryGetIdempotencyKey(out var key))
            {
                return StatusCode((int)HttpStatusCode.BadRequest, IdempotencyKey.InvalidMessage);
            }

            var userId = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;

            try
            {
                if (key == null || userId == null)
                {
                    var result = await BizLogic.Recognize(request?.Base64);
                    return Ok(result);
                }

                // An invalid recording is answered before the key is looked up, so it is never stored.
                var base64 = request?.Base64;
                BizLogic.ValidateRecording(base64);

                // The shared work captures only the biz logic and the recording, never this request's connection,
                // so it still finishes (and is stored) when the client that started it disconnects.
                var call = _idempotencyStore.Run(userId, key, IdempotencyStore<RecognizedSongModel>.HashBody(base64), () => BizLogic.Recognize(base64));
                if (call.Replayed)
                {
                    Response.Headers[IdempotencyKey.ReplayedHeaderName] = "true";
                }

                return Ok(await call.Result);
            }
            catch (IdempotencyKeyReusedException ex)
            {
                return StatusCode((int)HttpStatusCode.UnprocessableEntity, ex.Message);
            }
            catch (RecognitionFailedException ex)
            {
                // The cause is already logged; only the public message is returned.
                return StatusCode((int)ex.StatusCode, ex.Message);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, ex.Message);
                return StatusCode((int)HttpStatusCode.InternalServerError, "Something wrong happened in our servers, please try again or contact an administrator");
            }
        }

        // No header: true with a null key. Several values, or one outside the allowed format: false.
        private bool TryGetIdempotencyKey(out string key)
        {
            key = null;

            if (!Request.Headers.TryGetValue(IdempotencyKey.HeaderName, out var values))
            {
                return true;
            }

            if (values.Count != 1 || !IdempotencyKey.IsValid(values[0]))
            {
                return false;
            }

            key = values[0];
            return true;
        }
    }
}
