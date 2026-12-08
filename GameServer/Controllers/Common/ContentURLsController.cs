using GameServer.Implementation.Common;
using GameServer.Models;
using GameServer.Models.Response;
using GameServer.Utils;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System;

namespace GameServer.Controllers.Common
{
    public class ContentURLsController(Database database) : Controller
    {
        [Authorize]
        [AllowAnonymous]
        [Route("content_urls.xml")]
        public IActionResult Get()
        {
            var session = Session.GetSession(database, User);
            string serverURL = UserGeneratedContentUtils.GetCDNURL(Request);
	        string creationsURL = $"{serverURL}/player_creations/";
	        if (ContentTokenUtils.Enabled && session.SessionId != Guid.Empty)
    		    creationsURL = $"{serverURL}/dl/{ContentTokenUtils.Create(session.UserId, session.SessionId)}/player_creations/";

            var resp = new Response<ContentURLsResponse>
            {
                status = new ResponseStatus { id = 0, message = "Successful completion" },
                response = new ContentURLsResponse
                {
                    content_urls = new ContentURLs
                    {
                        total = 7,
                        server_uuid = "c139bd86-26a7-11e2-910b-02163e142639",
                        ContentURLList = [
                            new ContentURL { name = "s3_bucket", formats = "", url = $"{serverURL}/" },
                            new ContentURL { name = "player_avatars", formats = ".png", url = session.IsMNR ? $"{serverURL}/player_avatars/MNR/" : $"{serverURL}/player_avatars/" },
                            new ContentURL { name = "announcements", formats = "png", url = $"{serverURL}/announcements/" },
                            new ContentURL { name = "player_creations", formats = "data.bin, preview_image.png, data.jpg", url = creationsURL },
                            new ContentURL { name = "ps3_player_creations", formats = "data.bin, preview_image.png", url = creationsURL },
                            new ContentURL { name = "content_updates", formats = "data.bin", url = $"{serverURL}/content_updates/" },
                            new ContentURL { name = "ghost_car_data", formats = "data.bin", url = $"{serverURL}/ghost_car_data/" }
                        ]
                    },
                    magic_moment = new MagicMoment { scea = true, scee = true, sceasia = true, scej = true }
                }
            };
            return Content(resp.Serialize(), "application/xml;charset=utf-8");
        }
    }
}
